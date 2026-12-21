using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Pools;
using STS2RitsuLib.Combat.HandSize;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂初始遗物「大黄蜂遗物」（暂定名）。
/// 当前阶段承载的全局规则：
/// - 灵丝系统：使用 RitsuLib 次级战斗资源（<see cref="SilkResource"/>）独立存储，初始 0、上限 9、无回合开始保底回丝；
///   每打出 1 张【织针攻击】卡牌，通过 <see cref="AfterCardPlayed"/> 回复 1 点灵丝（不超过 9）。
/// - 手牌上限：持有本遗物的玩家手牌上限突破至 14 张（通过 RitsuLib 的 <see cref="IMaxHandSizeModifier"/>
///   按玩家计算，不影响其他原版角色与联机队友）。
/// - 卡池锁定：持有本遗物的玩家只能获得 HornetCardPool 内的卡牌（诅咒牌 Curse、状态牌 Status 除外），
///   通过奖励选项钩子与补丁（Patches/HornetCardPoolLockPatches.cs）双层拦截。
/// 初始牌强制回手与纹章切换留待后续阶段接入。
/// </summary>
public sealed class HornetStarterRelic : ModRelicTemplate, IMaxHandSizeModifier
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

    // ===== 灵丝系统（阶段二 · RitsuLib 次级战斗资源）=====

    /// <summary>
    /// 【织针攻击】触发：打出带有该关键词的己方卡牌后，回复 1 点灵丝（由副资源定义硬限制上限 9）。
    /// 所有客户端按相同出牌顺序执行，灵丝变更经 SecondaryResourceCmd 记录到 RitsuLib 战斗历史，联机确定性安全。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner?.Creature != base.Owner.Creature)
        {
            return;
        }

        if (!SilkKeywords.IsNeedleAttack(cardPlay.Card))
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, SilkResource.NeedleAttackSilkGain, this);
    }

    // ===== 手牌上限突破至 14 张（阶段二）=====

    /// <summary>
    /// RitsuLib 手牌上限修改器：仅对本遗物持有者增加 (14 - 10) = 4 张手牌上限，
    /// 其他原版角色与联机队友仍按原版/各自修正计算。
    /// </summary>
    public int ModifyMaxHandSize(Player player, int currentMaxHandSize)
    {
        if (player != base.Owner)
        {
            return currentMaxHandSize;
        }

        return currentMaxHandSize + (SilkResource.HornetMaxHandSize - SilkResource.VanillaMaxHandSize);
    }

    // ===== 卡池锁定（阶段二）=====

    /// <summary>
    /// 上游过滤（Late 阶段，晚于棱镜碎片/CharacterCards 等早期修改器）：
    /// 将本遗物持有者的卡牌奖励候选池强制限定为 HornetCardPool（即使持有棱镜碎片或特殊修饰符）。
    /// 保留原有 CardPoolFilter（例如按稀有度/类型过滤）。
    /// </summary>
    public override CardCreationOptions ModifyCardRewardCreationOptionsLate(Player player, CardCreationOptions options)
    {
        if (player != base.Owner)
        {
            return options;
        }

        return options.WithCardPools([ModelDb.CardPool<HornetCardPool>()]);
    }

    /// <summary>
    /// 奖励选项最终兜底：移除任何不属于 HornetCardPool 且非 Curse/Status 的奖励卡牌
    /// （防止其他遗物/修饰符在后期向奖励列表中注入他池卡牌）。
    /// </summary>
    public override bool TryModifyCardRewardOptionsLate(
        Player player,
        List<CardCreationResult> cardRewardOptions,
        CardCreationOptions creationOptions)
    {
        if (player != base.Owner || cardRewardOptions.Count == 0)
        {
            return false;
        }

        int removed = cardRewardOptions.RemoveAll(result => result.Card == null || !SilkResource.IsCardAllowedForHornet(result.Card));
        return removed > 0;
    }

    /// <summary>后期阶段不再额外修正手牌上限。</summary>
    public int ModifyMaxHandSizeLate(Player player, int currentMaxHandSize)
    {
        return currentMaxHandSize;
    }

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
