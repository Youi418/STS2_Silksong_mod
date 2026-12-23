namespace SilksongMod.Cards;

/// <summary>
/// 建筑师纹章专属 `[建筑师]攻击`：1 费，攻击，带【织针】，造成 2(3) 点伤害 3 次（按牌产 1 丝）。
/// </summary>
public sealed class HornetArchitectAttack : HornetCrestAttackCard
{
    public HornetArchitectAttack()
        : base("silksong_mod_card_hornet_architect_attack")
    {
    }

    protected override decimal BaseDamage => 2m;

    protected override decimal UpgradeDamage => 1m;

    protected override int HitCount => 3;
}
