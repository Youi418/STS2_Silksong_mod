// TODO(TEMP-TEST): 仅用于测试的临时遗物（战斗中右键一键回满灵丝），验收完成后整文件删除。
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 仅用于测试的临时遗物「[测试] 满丝线轴」：
/// - 不进入随机奖励池（Starter 稀有度）；
/// - 图标直接复用原版占位（不新增图片资源）；
/// - 仅在战斗中响应右键点击：将大黄蜂当前灵丝一键回复至上限。
/// TODO(TEMP-TEST): 验收完成后删除本文件、初始化器注册、Hornet.LocalStartingRelics 条目及本地化条目。
/// </summary>
public sealed class HornetDebugFullSilkRelic : ModRelicTemplate, IModRightClickableRelic
{
    public override RelicRarity Rarity => RelicRarity.Starter;

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.VanillaRelicIconPlaceholder,
        SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder,
        SilksongAssetPaths.VanillaRelicBigIconPlaceholder);

    // TODO(TEMP-TEST)
    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        return ReferenceEquals(context.Model, this) && CombatManager.Instance.IsInProgress;
    }

    // TODO(TEMP-TEST)
    public bool CanExecuteRightClick(ModRightClickExecutionContext context)
    {
        return CombatManager.Instance.IsInProgress
               && context.Player != null
               && HornetCrestRules.IsHornetPlayer(context.Player);
    }

    // TODO(TEMP-TEST)
    public async Task OnRightClick(ModRightClickExecutionContext context)
    {
        Player? player = context.Player;
        if (player == null)
        {
            return;
        }

        int missing = SilkResource.GetMaxSilk(player) - SilkResource.GetSilk(player);
        if (missing > 0)
        {
            await SilkResource.GainSilk(player, missing, this);
        }
    }
}
