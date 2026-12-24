namespace EliteMud.Server;

/// <summary>
/// A database the server refuses to start with, because it has characters it could only load without what they know. The
/// message says which file it is and what to do.
/// </summary>
internal sealed class OldDatabaseException(string databasePath) : Exception(
    $"The database {databasePath} has characters saved before skills and spells were stored one row each. This version " +
    "can't load what they know, so it doesn't start. Nothing in the database was changed. It has to be cleared: move or " +
    "delete that file, and the -wal and -shm files beside it if there are any, then start the server again. It creates " +
    "a new database, without accounts or characters.");
