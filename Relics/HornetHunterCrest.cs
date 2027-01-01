using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂（Hornet）猎手纹章：
/// - 槽位配置：白 1（开 1/锁 0）、红 2（开 1/锁 1）、蓝 2（开 1/锁 1）、黄 2（开 1/锁 1）；
/// - 贴图零复制复用现有 silksong_mod_relic_hunter_crest.png / _outline.png；
/// - 本遗物仅保存跨战斗【专注】数据（<see cref="FocusHits"/>）与展示；全部战斗钩子已迁至角色本体级驱动器
///   <see cref="HornetCharacterCombatDriver"/>（即使遗物被 Boss 禁用/融化也照常生效）：
/// - 绑定专属牌：`[猎手]攻击`（<see cref="HornetHunterAttack"/>）与 `[猎手]缚丝`（<see cref="HornetHunterBind"/>）。
/// </summary>
public sealed class HornetHunterCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hunter_crest";

    public override RelicRarity Rarity => RelicRarity.Starter;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 1;

    public override Type AttackCardType => typeof(HornetHunterAttack);

    public override Type BindCardType => typeof(HornetHunterBind);

    /// <summary>猎手纹章对应的「蓄力斩」形态（接入猎手专注乘区与跨纹章切换继承）。</summary>
    public override Type? ChargeAttackCardType => typeof(HornetHunterChargeSlash);

    private int _focusHits;

    /// <summary>[SavedProperty] 猎手跨战斗累计专注命中次数（战斗内无上限，仅防 int 溢出；战斗结束封顶 8 层后跨战斗保留，读档保留，任意 &gt; 0 生命伤害减半）。</summary>
    [SavedProperty]
    public int FocusHits
    {
        get => _focusHits;
        set => _focusHits = Math.Max(0, SilksongModSettings.HighCeilingMode ? value : Math.Min(value, HornetHunterFocusRules.StandardFocusCap));
    }

    /// <summary>
    /// 贴图零复制复用：直接指向已存在的 silksong_mod_relic_hunter_crest.png 与 _outline.png，
    /// 缺图时通过 ExistsOrPlaceholder 自动回退原版占位。
    /// </summary>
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

    /// <summary>由角色本体驱动器刷新专注遗物角标显示（仅可变实例）。</summary>
    internal void NotifyFocusChanged()
    {
        if (base.IsMutable)
        {
            InvokeDisplayAmountChanged();
        }
    }
}
