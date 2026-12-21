using System.Reflection;
using Godot.Bridge;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using SilksongMod.Cards;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Patches;
using SilksongMod.Pools;
using SilksongMod.Powers;
using SilksongMod.Relics;
using STS2RitsuLib;
using STS2RitsuLib.Keywords;
using STS2RitsuLib.Patching.Core;

namespace SilksongMod;

[ModInitializer(nameof(Initialize))]
public static class SilksongModInitializer
{
    public const string ModId = "silksong_mod";

    public static void Initialize()
    {
        ScriptManagerBridge.LookupScriptsInAssembly(Assembly.GetExecutingAssembly());

        // 先注册 RitsuLib 次级战斗资源「灵丝」与卡面耗丝角标 UI：
        // 必须在内容包 Apply（卡牌构造并调用 SecondaryCosts().Set(...)）之前完成。
        SilkResource.Register();

        RitsuLibFramework.CreateContentPack(ModId)
            // 模组关键词：【织针攻击】【滞空】【限空】【佩戴】（附带卡面描述自动追加与悬停提示）
            .CardKeywordOwnedByLocNamespace(
                SilkKeywords.NeedleAttackStem,
                iconPath: null,
                cardDescriptionPlacement: ModKeywordCardDescriptionPlacement.AfterCardDescription,
                includeInCardHoverTip: true)
            .CardKeywordOwnedByLocNamespace(
                SilkKeywords.StayAirborneStem,
                iconPath: null,
                cardDescriptionPlacement: ModKeywordCardDescriptionPlacement.AfterCardDescription,
                includeInCardHoverTip: true)
            .CardKeywordOwnedByLocNamespace(
                SilkKeywords.AirborneOnlyStem,
                iconPath: null,
                cardDescriptionPlacement: ModKeywordCardDescriptionPlacement.AfterCardDescription,
                includeInCardHoverTip: true)
            .CardKeywordOwnedByLocNamespace(
                SilkKeywords.WornStem,
                iconPath: null,
                cardDescriptionPlacement: ModKeywordCardDescriptionPlacement.AfterCardDescription,
                includeInCardHoverTip: true)
            .Character<Hornet>()
            // 新版 6 张初始牌 + 1 张衍生形态牌「冲刺攻击」（Token，不进随机卡池/奖励池）
            .Card<HornetCardPool, HornetAttack>()
            .Card<HornetCardPool, HornetDash>()
            .Card<HornetCardPool, HornetDashAttack>()
            .Card<HornetCardPool, HornetJump>()
            .Card<HornetCardPool, HornetDive>()
            .Card<HornetCardPool, HornetBind>()
            .Card<HornetCardPool, HornetChargeAttack>()
            // 4 张 [测试] 验收牌 + 1 张生成的占位令牌牌（Token 稀有度，不进入随机卡池）
            .Card<HornetCardPool, HornetTestBlock>()
            .Card<HornetCardPool, HornetTestSilkStrike>()
            .Card<HornetCardPool, HornetTestFillHand>()
            .Card<HornetCardPool, HornetTestAirborneDraw>()
            .Card<HornetCardPool, HornetFillerCard>()
            // 9 张 [占位] 奖励池占位牌：覆盖 Common / Uncommon / Rare × Attack / Skill / Power，
            // 防止战后卡牌奖励（3 选 1）与商店因缺少常规稀有度卡牌而生成失败；正式卡池内容补齐后整组移除。
            .Card<HornetCardPool, HornetPlaceholderCommonAttack>()
            .Card<HornetCardPool, HornetPlaceholderCommonSkill>()
            .Card<HornetCardPool, HornetPlaceholderCommonPower>()
            .Card<HornetCardPool, HornetPlaceholderUncommonAttack>()
            .Card<HornetCardPool, HornetPlaceholderUncommonSkill>()
            .Card<HornetCardPool, HornetPlaceholderUncommonPower>()
            .Card<HornetCardPool, HornetPlaceholderRareAttack>()
            .Card<HornetCardPool, HornetPlaceholderRareSkill>()
            .Card<HornetCardPool, HornetPlaceholderRarePower>()
            .Relic<HornetRelicPool, HornetStarterRelic>()
            .Relic<HornetRelicPool, HunterCrest>()
            // 专属状态与延后结算 Power
            .Power<AirbornePower>()
            .Power<ChargeAttackPendingPower>()
            .Apply();

        // 全局规则补丁：完全无格挡、灵丝计数器挂载、空中优先抽限空/免疫荆棘、卡池锁定（上游过滤 + 入牌堆底层兜底）
        var rulePatcher = RitsuLibFramework.CreatePatcher(ModId, "HornetRulePatches");
        rulePatcher.RegisterPatch<HornetBlockBanCommandPatch>();
        rulePatcher.RegisterPatch<HornetBlockBanInternalPatch>();
        rulePatcher.RegisterPatch<HornetSilkCounterAttachPatch>();
        rulePatcher.RegisterPatch<HornetAirborneDrawPriorityPatch>();
        rulePatcher.RegisterPatch<HornetThornsImmunityPatch>();
        rulePatcher.RegisterPatch<HornetWornRetainPatch>();
        rulePatcher.RegisterPatch<HornetWornRemovablePatch>();
        rulePatcher.RegisterPatch<HornetWornDeckTransformablePatch>();
        rulePatcher.RegisterPatch<HornetWornDeckRemoveGuardPatch>();
        rulePatcher.RegisterPatch<HornetWornTransformGuardPatch>();
        rulePatcher.RegisterPatch<HornetWornAddDuplicateGuardPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockRewardOptionsPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockMerchantPoolPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockMerchantColorlessPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockDistinctCombatPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockForCombatPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockTransformationPatch>();
        rulePatcher.RegisterPatch<HornetCardPoolLockPileAddPatch>();
        rulePatcher.PatchAll();

        var patcher = RitsuLibFramework.CreatePatcher(ModId, "CardVisualPatches");
        patcher.RegisterPatch<HornetCardRenderPatch>();
        patcher.RegisterPatch<HornetCardPortraitPatch>();
        patcher.RegisterPatch<HornetCardPoolResetPatch>();
        patcher.RegisterPatch<HornetEnergyIconPathPatch>();
        patcher.PatchAll();

        var audioPatcher = RitsuLibFramework.CreatePatcher(ModId, "HornetSelectAudioPatches");
        audioPatcher.RegisterPatch<HornetCharacterSelectAudioPatch>();
        audioPatcher.RegisterPatch<HornetCharacterSelectClosedPatch>();
        audioPatcher.RegisterPatch<HornetCharacterSelectBeginRunPatch>();
        audioPatcher.RegisterPatch<HornetSelectSfxInterceptPatch>();
        audioPatcher.PatchAll();

        Log.Info("[SilksongMod] 模组加载成功！");
    }
}
