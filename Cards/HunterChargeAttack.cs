namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属蓄力攻击牌「猎手蓄力攻击」（Token，不进随机池）：
/// 1 费（默认），【织针攻击】【滞空】【佩戴】，空中可打；
/// 猎手专属：造成 2 段伤害，每段为当前普通攻击牌伤害的 1.4 倍（按 STS2 原版口径向下截断）；
/// 打出后统一变回通用「蓄力」并解除蓄力状态与全部禁用。
/// </summary>
public sealed class HunterChargeAttack : LittleHornetCrestChargeAttackCard
{
    private const decimal HunterChargeDamageMultiplier = 1.4m;
    private const int HunterChargeHitCount = 2;

    protected override string AssetEntry => "silksong_mod_card_hunter_charge_attack";

    protected override decimal DamageMultiplier => HunterChargeDamageMultiplier;

    protected override int HitCount => HunterChargeHitCount;
}
