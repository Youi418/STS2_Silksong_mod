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
            // 模组关键词：大黄蜂【织针】、小黄蜂【织针攻击】【滞空】【限空】【佩戴】（附带卡面描述自动追加与悬停提示）
            .CardKeywordOwnedByLocNamespace(
                SilkKeywords.NeedleStem,
                iconPath: null,
                cardDescriptionPlacement: ModKeywordCardDescriptionPlacement.AfterCardDescription,
                includeInCardHoverTip: true)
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
            // 两名角色：小黄蜂（LittleHornet，保留实验性六身位/猎手纹章机制）与新大黄蜂（Hornet，白板重做骨架）
            .Character<LittleHornet>()
            .Character<Hornet>()
            // 小黄蜂：3 张通用固定牌（冲刺/跳跃/蓄力）+ 猎手纹章 5 张专属牌（含 2 张 Token 衍生形态）
            .Card<LittleHornetCardPool, HunterAttack>()
            .Card<LittleHornetCardPool, LittleHornetDash>()
            .Card<LittleHornetCardPool, HunterDashAttack>()
            .Card<LittleHornetCardPool, LittleHornetJump>()
            .Card<LittleHornetCardPool, HunterDive>()
            .Card<LittleHornetCardPool, HunterBind>()
            .Card<LittleHornetCardPool, LittleHornetCharge>()
            .Card<LittleHornetCardPool, HunterChargeAttack>()
            // 小黄蜂 9 张防崩奖励占位牌（Common / Uncommon / Rare × Attack / Skill / Power）
            .Card<LittleHornetCardPool, LittleHornetPlaceholderCommonAttack>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderCommonSkill>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderCommonPower>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderUncommonAttack>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderUncommonSkill>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderUncommonPower>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderRareAttack>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderRareSkill>()
            .Card<LittleHornetCardPool, LittleHornetPlaceholderRarePower>()
            .Relic<LittleHornetRelicPool, LittleHornetStarterRelic>()
            .Relic<LittleHornetRelicPool, HunterCrest>()
            // 新大黄蜂：Batch 2 初始定稿牌（4 [猎手]攻击 + 4 丝幕防御 + 1 [猎手]缚丝）、过渡牌、独立防崩奖励占位牌
            .Card<HornetCardPool, HornetHunterAttack>()
            .Card<HornetCardPool, HornetHunterBind>()
            .Card<HornetCardPool, HornetStrike>()
            .Card<HornetCardPool, HornetDefend>()
            .Card<HornetCardPool, HornetSilkWeave>()
            // 新大黄蜂白卡池（灵丝技能）
            .Card<HornetCardPool, HornetSilkSpear>()
            .Card<HornetCardPool, HornetSilkStorm>()
            .Card<HornetCardPool, HornetSilkBladeDash>()
            .Card<HornetCardPool, HornetPlaceholderCommonAttack>()
            .Card<HornetCardPool, HornetPlaceholderCommonSkill>()
            .Card<HornetCardPool, HornetPlaceholderCommonPower>()
            .Card<HornetCardPool, HornetPlaceholderUncommonAttack>()
            .Card<HornetCardPool, HornetPlaceholderUncommonSkill>()
            .Card<HornetCardPool, HornetPlaceholderUncommonPower>()
            .Card<HornetCardPool, HornetPlaceholderRareAttack>()
            .Card<HornetCardPool, HornetPlaceholderRareSkill>()
            .Card<HornetCardPool, HornetPlaceholderRarePower>()
            .Relic<HornetRelicPool, HornetBaseRelic>()
            .Relic<HornetRelicPool, WeaverSpindle>()
            .Relic<HornetRelicPool, HornetHunterCrest>()
            // 小黄蜂专属状态 Power：空中 / 蓄力 / 身位 / 朝左 / 朝右 / 猎手专注
            .Power<AirbornePower>()
            .Power<ChargingPower>()
            .Power<LittleHornetPositionPower>()
            .Power<FacingLeftPower>()
            .Power<FacingRightPower>()
            .Power<HunterFocusPower>()
            // 新大黄蜂专属状态 Power：猎手专注
            .Power<HornetHunterFocusPower>()
            .Apply();

        // 阶段 B：订阅空间系统预留的单次生命损失事件（碰撞 10 点固定伤害清零猎手专注）。
        LittleHornetSpatialRules.SingleHpLossNotified -= HunterFocusRules.OnSingleHpLossNotified;
        LittleHornetSpatialRules.SingleHpLossNotified += HunterFocusRules.OnSingleHpLossNotified;

        // 全局规则补丁：无格挡、灵丝计数器、空中优先抽限空/全反伤免疫、卡池锁定与牌组唯一性、
        // 全局禁升级、不可丢失遗物保护、纹章状态读档同步、【佩戴】防删/防变形/对账
        var rulePatcher = RitsuLibFramework.CreatePatcher(ModId, "LittleHornetRulePatches");
        rulePatcher.RegisterPatch<LittleHornetBlockBanCommandPatch>();
        rulePatcher.RegisterPatch<LittleHornetBlockBanInternalPatch>();
        rulePatcher.RegisterPatch<LittleHornetNoUpgradeCardPatch>();
        rulePatcher.RegisterPatch<LittleHornetNoUpgradeInternalPatch>();
        rulePatcher.RegisterPatch<LittleHornetProtectedRelicMeltPatch>();
        rulePatcher.RegisterPatch<LittleHornetProtectedRelicRemovePatch>();
        rulePatcher.RegisterPatch<LittleHornetProtectedRelicReplacePatch>();
        rulePatcher.RegisterPatch<LittleHornetProtectedRelicTradablePatch>();
        rulePatcher.RegisterPatch<LittleHornetCrestInventorySyncPatch>();
        rulePatcher.RegisterPatch<HornetSilkCounterAttachPatch>();
        rulePatcher.RegisterPatch<LittleHornetAirborneDrawPriorityPatch>();
        rulePatcher.RegisterPatch<LittleHornetThornsImmunityPatch>();
        rulePatcher.RegisterPatch<LittleHornetFlameBarrierImmunityPatch>();
        rulePatcher.RegisterPatch<LittleHornetReflectImmunityPatch>();
        rulePatcher.RegisterPatch<LittleHornetWornRetainPatch>();
        rulePatcher.RegisterPatch<LittleHornetWornRemovablePatch>();
        rulePatcher.RegisterPatch<LittleHornetWornDeckTransformablePatch>();
        rulePatcher.RegisterPatch<LittleHornetWornDeckRemoveGuardPatch>();
        rulePatcher.RegisterPatch<LittleHornetWornTransformGuardPatch>();
        rulePatcher.RegisterPatch<LittleHornetWornAddDuplicateGuardPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockRewardOptionsPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockMerchantPoolPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockMerchantColorlessPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockDistinctCombatPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockForCombatPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockTransformationPatch>();
        rulePatcher.RegisterPatch<LittleHornetCardPoolLockPileAddPatch>();
        // 阶段 A：六身位空间系统（多段攻击前 3 段免疫、敌人行动段数重置、身位/朝向 Power 不可移除）
        rulePatcher.RegisterPatch<LittleHornetMultiAttackSegmentImmunityPatch>();
        rulePatcher.RegisterPatch<LittleHornetEnemyMoveSegmentResetPatch>();
        rulePatcher.RegisterPatch<LittleHornetSpatialPowerRemovalGuardPatch>();
        // 阶段 B：伤害融合减伤 / 单段 20 上限 / 猎手专注独立增伤（Hook.ModifyDamage Postfix）
        rulePatcher.RegisterPatch<LittleHornetDamageModifierPatch>();
        rulePatcher.PatchAll();

        // 大黄蜂专属规则补丁：
        // 敌人行动穿盾段数重置、织者纺锤/纹章受保护遗物拦截、[纹章]缚丝锁定牌组卡拦截、纹章读档状态同步
        var hornetRulePatcher = RitsuLibFramework.CreatePatcher(ModId, "HornetRulePatches");
        hornetRulePatcher.RegisterPatch<HornetEnemyMoveSegmentResetPatch>();
        hornetRulePatcher.RegisterPatch<HornetProtectedRelicMeltPatch>();
        hornetRulePatcher.RegisterPatch<HornetProtectedRelicRemovePatch>();
        hornetRulePatcher.RegisterPatch<HornetProtectedRelicReplacePatch>();
        hornetRulePatcher.RegisterPatch<HornetProtectedRelicTradablePatch>();
        hornetRulePatcher.RegisterPatch<HornetLockedDeckCardRemovablePatch>();
        hornetRulePatcher.RegisterPatch<HornetLockedDeckCardTransformablePatch>();
        hornetRulePatcher.RegisterPatch<HornetLockedDeckCardRemoveGuardPatch>();
        hornetRulePatcher.RegisterPatch<HornetLockedDeckCardTransformGuardPatch>();
        hornetRulePatcher.RegisterPatch<HornetCrestInventorySyncPatch>();
        hornetRulePatcher.PatchAll();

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
