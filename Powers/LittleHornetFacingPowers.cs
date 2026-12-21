using MegaCrit.Sts2.Core.Entities.Powers;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 朝向 Power 通用基类（互斥的单层 Power：<see cref="FacingLeftPower"/> / <see cref="FacingRightPower"/>）：
/// 大黄蜂自身与场上每只敌人各持独立朝向 Power，记录底层状态并清晰显示；
/// 不翻转任何立绘；敌方朝向仅对大黄蜂生效，不影响联机队友。
/// 受保护不可被净化/移除。
/// </summary>
public abstract class LittleHornetFacingPower : ModPowerTemplate, ILittleHornetSpatialProtectedPower
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>该朝向 Power 代表的绝对方向（朝左 / 朝右）。</summary>
    public abstract FacingDirection Direction { get; }

    protected abstract string ModIconPath { get; }

    /// <summary>缺图时各自独立的原版占位图标，左右朝向视觉可区分。</summary>
    protected abstract string PlaceholderIconPath { get; }

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(ModIconPath, PlaceholderIconPath),
        SilksongAssetPaths.ExistsOrPlaceholder(ModIconPath, PlaceholderIconPath));
}

/// <summary>朝左：持有者当前朝向为「朝左」。</summary>
public sealed class FacingLeftPower : LittleHornetFacingPower
{
    public override FacingDirection Direction => FacingDirection.Left;

    protected override string ModIconPath => SilksongAssetPaths.FacingLeftPowerIcon();

    protected override string PlaceholderIconPath =>
        SilksongAssetPaths.VanillaFacingLeftPowerIconPlaceholder;
}

/// <summary>朝右：持有者当前朝向为「朝右」。</summary>
public sealed class FacingRightPower : LittleHornetFacingPower
{
    public override FacingDirection Direction => FacingDirection.Right;

    protected override string ModIconPath => SilksongAssetPaths.FacingRightPowerIcon();

    protected override string PlaceholderIconPath =>
        SilksongAssetPaths.VanillaFacingRightPowerIconPlaceholder;
}
