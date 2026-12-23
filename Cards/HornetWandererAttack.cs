namespace SilksongMod.Cards;

/// <summary>
/// 漫游者纹章专属 `[漫游者]攻击`：1 费，攻击，带【织针】，造成 3(5) 点伤害 2 次（按牌产 1 丝）。
/// </summary>
public sealed class HornetWandererAttack : HornetCrestAttackCard
{
    public HornetWandererAttack()
        : base("silksong_mod_card_hornet_wanderer_attack")
    {
    }

    protected override decimal BaseDamage => 3m;

    protected override decimal UpgradeDamage => 2m;

    protected override int HitCount => 2;
}
