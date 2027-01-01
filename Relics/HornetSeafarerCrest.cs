using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 远航者纹章（第 1 / 2 层 Boss 战后随机掉落，<see cref="RelicRarity.Event"/>）：
/// - 槽位：白 1（开 1/锁 0）｜红 2（开 1/锁 1）｜蓝 2（开 1/锁 1）｜黄 2（开 1/锁 1）；
/// - 常驻被动【潮汐铸力】：每触发 1 次【缚丝】执行级（远航者 3 连缚丝即 3 次，多重缚丝器/储备缚丝同样计入），
///   永久获得 1 点原版【力量】；
/// - 专属牌：`[远航者]攻击`（奇数次施加易伤 / 偶数次额外伤害并无视格挡）、
///   `[远航者]缚丝`（5 丝，连续发动 3 次缚丝：每次获得 4 点格挡并回复 2(3) 点生命，配额耗尽后转为 6(7) 点格挡）、
///   `[远航者]蓄力斩`（全体敌人 5(7) 点普通伤害 × 4 次）。
/// </summary>
public sealed class HornetSeafarerCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_seafarer_crest";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 1;

    public override Type AttackCardType => typeof(HornetSeafarerAttack);

    public override Type BindCardType => typeof(HornetSeafarerBind);

    public override Type? ChargeAttackCardType => typeof(HornetSeafarerChargeSlash);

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

    public override Task AfterObtained()
    {
        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        return Task.CompletedTask;
    }
}
