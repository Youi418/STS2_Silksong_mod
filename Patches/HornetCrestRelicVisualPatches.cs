using MegaCrit.Sts2.Core.Nodes.Relics;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【顶部遗物栏 · 激活纹章白色辉光】
/// 在 <c>NRelicInventoryHolder.RefreshStatus</c> 后，根据纹章 Status 切换 Icon 纹理与 Outline 可见性：
/// Active 显示 crest_*_glow.png、Disabled 恢复原版暗灰细线遗物图标。
/// </summary>
public sealed class HornetCrestRelicHolderRefreshPatch : IPatchMethod
{
    public static string PatchId => "hornet_crest_relic_holder_refresh_glow";

    public static bool IsCritical => false;

    public static string Description =>
        "Apply active crest white glow texture or restore disabled crest line icon after NRelicInventoryHolder.RefreshStatus";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NRelicInventoryHolder), "RefreshStatus")
        ];
    }

    public static void Postfix(NRelicInventoryHolder __instance)
    {
        HornetCrestRelicVisuals.RefreshInventoryHolder(__instance);
    }
}

/// <summary>
/// 【顶部遗物栏 · NRelic 重载后辉光保持】
/// NRelic.Model setter 会先触发 ModelChanged/RefreshStatus 再执行 Reload，Reload 会把 Icon 还原为白线本体；
/// 在 Reload 后再次应用顶点位栏纹章的激活辉光 / 未激活原版图标，避免被覆盖。
/// </summary>
public sealed class HornetCrestRelicNodeReloadPatch : IPatchMethod
{
    public static string PatchId => "hornet_crest_relic_node_reload_glow";

    public static bool IsCritical => false;

    public static string Description =>
        "Re-apply active crest glow or disabled line icon after NRelic.Reload for top-bar relic nodes";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NRelic), "Reload")
        ];
    }

    public static void Postfix(NRelic __instance)
    {
        HornetCrestRelicVisuals.RefreshIfTopBarRelic(__instance);
    }
}
