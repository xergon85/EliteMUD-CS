using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The melee to-hit bonus, which comes off THAC0 in the roll (legacy hit(), fight.c:1380–1394, without its weapon
/// skill and drunkenness terms): strength's to-hit, hitroll, (int − 13) / 3 and (wis − 13) / 3, rounding toward 0.
/// </summary>
public sealed partial class ToHit : IStat
{
    public static string Key => "to_hit";

    private static int Calculate(
        Effective<Strength> strength,
        Effective<StrengthAdd> exceptional,
        Effective<Hitroll> hitroll,
        Effective<Intelligence> intelligence,
        Effective<Wisdom> wisdom) =>
        StrengthApply.ToHit(strength.Value, exceptional.Value)
        + hitroll.Value
        + (intelligence.Value - 13) / 3
        + (wisdom.Value - 13) / 3;
}
