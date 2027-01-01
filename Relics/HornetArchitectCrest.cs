using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 建筑师纹章（第 2 层「建筑师教堂」事件免费获取，<see cref="RelicRarity.Event"/>，不再进入 Boss 随机掉落池）：
/// - 槽位：白 0｜红 3（开 3/锁 0）｜蓝 2（开 0/锁 2）｜黄 2（开 0/锁 2）；
/// - 本遗物仅保留槽位/展示与非战斗事件数据；全部战斗被动（金币 ×1.3、红槽红工具 30% 返能、
///   空匣红工具自动弃置补抽）已迁至角色本体级驱动器 <see cref="HornetCharacterCombatDriver"/>，
///   即使遗物被 Boss 禁用/融化也照常生效；
/// - 专属牌：`[建筑师]攻击` / `[建筑师]缚丝` / `[建筑师]蓄力斩`。
/// </summary>
public sealed class HornetArchitectCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_architect_crest";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 0;

    public override int RedSlotTotal => 3;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 0;

    public override int DefaultUnlockedRed => 3;

    public override int DefaultUnlockedBlue => 0;

    public override int DefaultUnlockedYellow => 0;

    public override Type AttackCardType => typeof(HornetArchitectAttack);

    public override Type BindCardType => typeof(HornetArchitectBind);

    public override Type? ChargeAttackCardType => typeof(HornetArchitectChargeSlash);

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
