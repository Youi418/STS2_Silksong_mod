namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属 `[猎手]攻击`：1 费，攻击，带【织针】，造成 6(9) 点伤害；
/// 允许删除/变形，行动逻辑统一由 <see cref="HornetCrestAttackCard"/> 提供。
/// </summary>
public sealed class HornetHunterAttack : HornetCrestAttackCard
{
    public HornetHunterAttack()
        : base("silksong_mod_card_hornet_hunter_attack")
    {
    }
}
