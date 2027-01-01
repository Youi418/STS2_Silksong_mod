using System;
using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 野兽纹章（织巢礼拜堂三选一获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 2（开 2/锁 0）｜蓝 0｜黄 2（开 0/锁 2）；
/// - 专属牌：`[野兽]攻击` / `[野兽]缚丝`（0 费 / 4 丝，替换基础格挡与回血）/ `[野兽]蓄力斩`（15(22) + 1 层缓冲）；
/// - 缚丝效果由 <see cref="Powers.HornetBeastBindPower"/> 承载：本回合攻击后吸血（不限次数，不计配额），
///   织针攻击与蓄力斩 ×1.25 且对拥有格挡的目标伤害翻倍；
/// - 缚丝生效期间【血债血偿】：能量不足时可消耗生命值代替能量打出任意牌。
/// </summary>
public sealed class HornetBeastCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_beast_crest";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 0;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 2;

    public override int DefaultUnlockedBlue => 0;

    public override int DefaultUnlockedYellow => 0;

    public override Type AttackCardType => typeof(HornetBeastAttack);

    public override Type BindCardType => typeof(HornetBeastBind);

    public override Type? ChargeAttackCardType => typeof(HornetBeastChargeSlash);

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));
}
