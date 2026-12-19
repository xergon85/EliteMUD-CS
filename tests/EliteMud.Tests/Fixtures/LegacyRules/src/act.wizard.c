void roll_abilities(struct char_data *ch)
{
  ch->abilities.str = 11;
  ch->abilities.intel = 11;
  ch->abilities.wis = 11;
  ch->abilities.dex = 11;
  ch->abilities.con = 11;
  ch->abilities.cha = 11;
  switch (temp) {
  case CLASS_MAGIC_USER:
    ch->abilities.intel = 13;
    ch->abilities.wis = 13;
    break;
  case CLASS_WARRIOR:
    ch->abilities.str = 13;
    ch->abilities.con = 13;
    break;
  }
}

void do_start(struct char_data *ch)
{
  switch (GET_CLASS(ch)) {
  case CLASS_WARRIOR:
    SET_SKILL(ch, SKILL_PICK_LOCK, 10);
    break;
  }
}
