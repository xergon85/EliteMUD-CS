# Several lines sent at once all arrive, and a line is read as legacy reads it

## Why

> pasting several lines should work like in legacy

`TelnetSession.ReadLineAsync` returned at the first newline of a read and threw away the rest of its buffer, so of several
pasted lines only the first arrived. It matters more now that typed lines are queued (#168).

## Shape

A port of legacy `process_input` (comm.c:1144), in `TelnetSession`:

```
TelnetSession keeps what it has read but not yet returned (legacy t->inbuf, MAX_RAW_INPUT_LENGTH 512)
ReadLineAsync:
    a whole line already in the buffer? -> return it, keep the rest
    else read more; 512 bytes and still no newline -> close the connection (legacy "input overflow")
A line:  \r or \n ends it, several in a row count as one (ISNEWL)
         backspace removes the last character; anything else not printable ASCII is dropped
         over 255 characters (MAX_INPUT_LENGTH 256) -> cut, and "Line too long.  Truncated to:\r\n<line>" is sent
Telnet commands (IAC ...) are skipped as today, also when one is split across two reads
```

Callers don't change: the login loop and the game loop in `TelnetServer` still get one line per call, and null when the
client is gone.

What was wrong, besides the paste:
- No limit on a line: a client that never sends a newline grows the server's string without end.
- Control characters get through: an ESC typed into `say` reaches other players' terminals. Legacy keeps only printable
  characters (`isascii && isprint`).
- A bare `\r` doesn't end a line, and a telnet command split across two reads leaks into the text.

## Choices

- **Legacy's `!` and `^old^new` come later.** They are in the same legacy function. Options were: A, only the reading now;
  B, all of `process_input` at once. "The last line" has to be decided against aliases and `;`, which chained-commands
  brings. The owner: "A, not this time". Parked.
- **Non-ASCII input is dropped, as in legacy, for now.** The owner wants åäö: "i would like to support other language
  characters like åäö, we used to make macros to send #<ae> to support it via clients in legacy". Legacy kept input ASCII and
  turned `#<ae>` into ä on output (`scrcol.c:147`). Options were: A, drop non-ASCII here as legacy and do åäö as its own job
  (codes on output, the encoding, typing å directly); B, decode åäö in input now, which forces the encoding choice into this
  job while they'd still show as "?". The owner chose A; the åäö job is parked. `#<ae>` typed by a player must get through
  this job unchanged.

## Scenarios

The tests are in `TelnetInputTests`, which drive a real `TelnetSession` over a loopback socket pair as `TelnetEchoTests`
does.

1. **Pasted lines all arrive, in order.** `north\r\nlook\r\nscore\r\n` sent in one write gives `north`, `look`, `score` from
   three calls. A line split over two writes (`nor` then `th\r\n`) gives `north`.
   - Tests: `PastedLines_AllArrive_InOrder`, `ALineSplitOverTwoWrites_ArrivesWhole`,
     `ManyPastedLines_LongerThanTheBuffer_AllArrive` (100 lines in one write, more than the 512-byte buffer holds)
2. **At login too.** The account name and the password sent in one write log in, as when typed one at a time.
   - Tests: `AccountNameAndPassword_InOneWrite_LogIn`, which feeds the lines to the `AuthenticationHandler` one per call as
     `TelnetServer`'s login loop does
3. **Every newline counts, once.** `\r\n`, `\n`, `\r` and `\n\r` each end a line; `a\r\n\r\nb\r\n` gives `a` then `b`, as
   in legacy (blank lines between are not returned). Pressing Enter alone on an empty buffer still gives an empty line.
   - Tests: `EveryNewline_EndsALine` (one case per newline), `BlankLinesBetweenPastedLines_AreNotReturned`,
     `EnterAlone_GivesAnEmptyLine`
4. **Only what can be printed.** `ab\bc` gives `ac`; backspace on an empty line does nothing. ESC, other control characters
   and bytes over 127 are dropped: `say \x1b[31mhi` gives `say [31mhi`. `say #<ae>` gets through unchanged.
   - Tests: `OnlyPrintableAscii_IsKept` (backspace, backspace on an empty line, ESC, bell and tab, `#<ae>`),
     `BytesOver127_AreDropped`
5. **A long line is cut.** 300 characters and a newline give the first 255, and the player is sent
   "Line too long.  Truncated to:" followed by them.
   - Tests: `ALongLine_IsCut_AndThePlayerIsTold`, `ALongPassword_IsCut_WithoutShowingIt`
6. **A flood without a newline ends the connection.** 512 bytes without a newline: the read returns null and the connection
   is closed, as legacy's "input overflow". It is logged.
   - Tests: `AFloodWithoutANewline_EndsTheConnection`
7. **Telnet commands are still skipped**, also one split across two writes (`IAC` in one, `WONT ECHO` in the next).
   `ReadLineAsync_IgnoresTheClientsEchoReply` keeps passing.
   - Tests: `ATelnetCommand_SplitOverTwoWrites_IsSkipped`, `TelnetEchoTests.ReadLineAsync_IgnoresTheClientsEchoReply`

What must stay the same: a client typing one line at a time sees no difference; echo off at the password prompt works as
today; the 50-line queue (#168) still limits what waits. Neither `TelnetServer` nor the queue changed.

What players notice: pasting several commands (or a client that sends them at once) works, and nobody can colour or move
other players' screens with control characters.

## What changed

- `TelnetSession` keeps a 512-byte input buffer (`MaxRawInputLength`) between calls. `ReadLineAsync` first takes a whole
  line from it if there is one; otherwise it reads more into the free end of the buffer. Telnet commands are taken out as
  the bytes arrive, with what is left of a command carried over to the next read, so the buffer holds only text.
- A line is built from the buffer up to the first `\r` or `\n`: backspace removes the last character, only printable ASCII
  (32 to 126) is kept, at most 255 characters (`MaxLineLength`). Every `\r` and `\n` right after it is dropped with it, and
  the rest moves to the front of the buffer. A cut line sends "Line too long.  Truncated to:" and the line, as is, without
  colour codes translated, as legacy's `write_to_descriptor` did. While echo is off (a password prompt) nothing is sent.
- A full buffer without a newline logs "Closing a connection: input overflow" and drops the connection; the read returns
  null and `TelnetServer` handles it as any lost link.
- The read path allocates nothing per byte: the buffer and the line's `StringBuilder` belong to the session, and the
  per-call rented buffer is gone.

## Different on purpose

- **A cut password is not shown.** Legacy sent "Line too long.  Truncated to:" with the line even at a password prompt,
  so a password of 256 characters or more came back in plain text. With echo off the line is cut without a message.

- **Telnet commands don't count toward the 512 bytes**, since they are taken out as they arrive. Legacy didn't parse them at
  all; their bytes sat in its buffer and the printable ones could reach the line.
- **The overflow is at 512 bytes of text**; legacy's 512-byte buffer kept one byte for its terminating zero, so it closed at
  511.

## Left for later

- `!` (repeat the last line) and `^old^new` (repeat it with a change), from the same legacy function: parked, to be decided
  with aliases and `;`.
- åäö: typed directly they are dropped, as in legacy; `#<ae>` codes on output and the encoding are their own job (parked).
- `#` colour codes typed by players get through, as in legacy: not a reading question.
- Legacy doubled `$` in input for its own `act()` formatting; we have no such formatting, so nothing was ported.
- Telnet commands are still skipped as three bytes each, as before: a subnegotiation (`IAC SB ... IAC SE`) or an escaped
  255 (`IAC IAC`) is not understood.
- A `\r\n` that a client splits across two writes gives an extra empty line, as in legacy, since only newlines already read
  are counted as one.
