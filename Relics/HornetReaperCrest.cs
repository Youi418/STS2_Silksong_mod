using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 收割者纹章（织巢礼拜堂三选一获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 2（开 1/锁 1）｜蓝 2（开 1/锁 1）｜黄 2（开 1/锁 1）；
/// - 专属牌：`[收割者]攻击`（单体 6(9) + 40% 相邻溅射）/ `[收割者]缚丝`（3 层缚丝增益）/ `[收割者]蓄力斩`；
/// - 本遗物仅作数据存储与角标显示；全部战斗被动（无限灵丝上限、灵魂收割产灵丝球、回合能量、
///   灵魂挥霍耗丝增伤）已迁至角色本体级驱动器 <see cref="HornetCharacterCombatDriver"/>，
///   即使遗物被 Boss 禁用/融化也照常生效；
/// - 战斗内通过遗物角标（查询驱动器进度）实时显示 0/1/2 灵魂收割进度。
/// </summary>
public sealed class HornetReaperCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_reaper_crest";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool ShowCounter =>
        base.IsMutable
        && CombatManager.Instance.IsInProgress
        && ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this);

    public override int DisplayAmount => HornetCharacterCombatDriver.GetSoulHarvestCounter(base.IsMutable ? base.Owner : null);

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 1;

    public override Type AttackCardType => typeof(HornetReaperAttack);

    public override Type BindCardType => typeof(HornetReaperBind);

    public override Type? ChargeAttackCardType => typeof(HornetReaperChargeSlash);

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

    /// <summary>由角色本体驱动器刷新灵魂收割角标显示（仅可变实例）。</summary>
    internal void NotifySoulHarvestChanged()
    {
        if (base.IsMutable)
        {
            InvokeDisplayAmountChanged();
        }
    }
}
