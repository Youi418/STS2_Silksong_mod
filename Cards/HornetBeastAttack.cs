namespace SilksongMod.Cards;

/// <summary>
/// 野兽纹章专属 `[野兽]攻击`：1 费，攻击，带【织针】，造成 6(9) 点伤害（产 1 丝）；
/// 行动与表现统一由 <see cref="HornetCrestAttackCard"/> 提供。
/// </summary>
public sealed class HornetBeastAttack : HornetCrestAttackCard
{
    public HornetBeastAttack()
        : base("silksong_mod_card_hornet_beast_attack")
    {
    }
}
