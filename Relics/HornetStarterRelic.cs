using System;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂初始遗物「大黄蜂遗物」（暂定名）骨架。
/// 本轮仅完成注册、文案与占位图标；初始牌强制回手、纹章切换、灵丝上限与卡池锁定等机制留待后续阶段接入。
/// </summary>
public sealed class HornetStarterRelic : ModRelicTemplate
{
    /// <summary>
    /// 对应 ModelId：SILKSONG_MOD_RELIC_HORNET_STARTER_RELIC；资源文件名使用其全小写形式。
    /// </summary>
    private const string AssetFileStem = "silksong_mod_relic_hornet_starter_relic";

    public override RelicRarity Rarity => RelicRarity.Starter;

    /// <summary>
    /// 目标贴图路径：
    /// 主图/大图 res://silksong_mod/images/relics/silksong_mod_relic_hornet_starter_relic.png（256×256）
    /// 轮廓图   res://silksong_mod/images/relics/silksong_mod_relic_hornet_starter_relic_outline.png（256×256）
    /// 未放置真图时通过 ExistsOrPlaceholder 自动回退原版燃烧之血占位资源，避免加载报错。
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

    /// <summary>
    /// 当前激活的纹章类型，默认指向游戏开局自带的【猎手纹章】。
    /// 后续纹章系统统一读写此状态字段（并接入存档持久化与联机同步），本轮仅作占位。
    /// </summary>
    public Type ActiveCrestType { get; private set; } = typeof(HunterCrest);

    // ===== 扩展口：非战斗点击切换纹章 =====
    // 按设计总纲：仅在非战斗时间点击本遗物即可切换纹章，战斗中没有任何更换手段。
    // 已核对 RitsuLib 0.6.24 能力：提供 IModRightClickableRelic（右键 / 手柄取消键触发的同步交互），
    // 后续接入步骤：
    //   1. 让本类实现 IModRightClickableRelic，或在 Initialize 中用 RitsuLibFramework.RegisterRightClick 注册绑定；
    //   2. 在 CanExecuteRightClick 中用 !CombatManager.Instance.IsInProgress 拦截战斗内点击；
    //   3. 在 OnRightClick 中调用 TrySwitchActiveCrest，并同步刷新遗物状态与联机端。
    // 本轮暂不挂接任何点击事件，也不编写会抛错/空转的报错逻辑，保证骨架可安全运行。

    /// <summary>当前是否处于允许切换纹章的非战斗状态。</summary>
    public bool CanSwitchCrestNow => !CombatManager.Instance.IsInProgress;

    /// <summary>
    /// 纹章切换扩展口：仅在非战斗状态下校验纹章类型并更新 <see cref="ActiveCrestType"/>。
    /// 后续阶段补全“持有对应纹章遗物校验、遗物状态刷新与联机同步”。
    /// </summary>
    public bool TrySwitchActiveCrest(Type crestType)
    {
        if (!CanSwitchCrestNow
            || !typeof(RelicModel).IsAssignableFrom(crestType)
            || crestType == typeof(HornetStarterRelic))
        {
            return false;
        }

        ActiveCrestType = crestType;
        return true;
    }
}
