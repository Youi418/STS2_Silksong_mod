namespace SilksongMod.Cards;

/// <summary>
/// 收割者纹章专属 `[收割者]攻击`：1 费，攻击，带【织针】，造成 6(9) 点伤害（产 1 丝）；
/// 行动与表现统一由 <see cref="HornetCrestAttackCard"/> 提供。
/// </summary>
public sealed class HornetReaperAttack : HornetCrestAttackCard
{
    public HornetReaperAttack()
        : base("silksong_mod_card_hornet_reaper_attack")
    {
    }
}
