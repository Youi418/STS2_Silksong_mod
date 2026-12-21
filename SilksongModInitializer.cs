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
            // 6 张初始牌 + 2 张衍生形态牌（Token，不进随机卡池/奖励池）
            .Card<HornetCardPool, HornetAttack>()
            .Card<HornetCardPool, HornetDash>()
            .Card<HornetCardPool, HornetDashAttack>()
            .Card<HornetCardPool, HornetJump>()
            .Card<HornetCardPool, HornetDive>()
            .Card<HornetCardPool, HornetBind>()
            .Card<HornetCardPool, HornetCharge>()
            .Card<HornetCardPool, HornetChargeAttack>()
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
            // 专属状态 Power：空中 / 蓄力 / 身位 / 朝左 / 朝右 / 猎手专注 / 拼刀临时降力
            .Power<AirbornePower>()
            .Power<ChargingPower>()
            .Power<HornetPositionPower>()
            .Power<FacingLeftPower>()
            .Power<FacingRightPower>()
            .Power<HunterFocusPower>()
            .Power<HunterParryStrengthDownPower>()
            .Apply();

        // 阶段 B：订阅空间系统预留的单次生命损失事件（碰撞 10 点固定伤害清零猎手专注）。
        HornetSpatialRules.SingleHpLossNotified -= HunterFocusRules.OnSingleHpLossNotified;
        HornetSpatialRules.SingleHpLossNotified += HunterFocusRules.OnSingleHpLossNotified;

        // 全局规则补丁：无格挡、灵丝计数器、空中优先抽限空/全反伤免疫、卡池锁定与牌组唯一性、
        // 全局禁升级、不可丢失遗物保护、纹章状态读档同步、【佩戴】防删/防变形/对账
        var rulePatcher = RitsuLibFramework.CreatePatcher(ModId, "HornetRulePatches");
        rulePatcher.RegisterPatch<HornetBlockBanCommandPatch>();
        rulePatcher.RegisterPatch<HornetBlockBanInternalPatch>();
        rulePatcher.RegisterPatch<HornetNoUpgradeCardPatch>();
        rulePatcher.RegisterPatch<HornetNoUpgradeInternalPatch>();
        rulePatcher.RegisterPatch<HornetProtectedRelicMeltPatch>();
        rulePatcher.RegisterPatch<HornetProtectedRelicRemovePatch>();
        rulePatcher.RegisterPatch<HornetProtectedRelicReplacePatch>();
        rulePatcher.RegisterPatch<HornetProtectedRelicTradablePatch>();
        rulePatcher.RegisterPatch<HornetCrestInventorySyncPatch>();
        rulePatcher.RegisterPatch<HornetSilkCounterAttachPatch>();
        rulePatcher.RegisterPatch<HornetAirborneDrawPriorityPatch>();
        rulePatcher.RegisterPatch<HornetThornsImmunityPatch>();
        rulePatcher.RegisterPatch<HornetFlameBarrierImmunityPatch>();
        rulePatcher.RegisterPatch<HornetReflectImmunityPatch>();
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
        // 阶段 A：六身位空间系统（多段攻击前 3 段免疫、敌人行动段数重置、身位/朝向 Power 不可移除）
        rulePatcher.RegisterPatch<HornetMultiAttackSegmentImmunityPatch>();
        rulePatcher.RegisterPatch<HornetEnemyMoveSegmentResetPatch>();
        rulePatcher.RegisterPatch<HornetSpatialPowerRemovalGuardPatch>();
        // 阶段 B：伤害融合减伤 / 单段 20 上限 / 猎手专注独立增伤（Hook.ModifyDamage Postfix）
        rulePatcher.RegisterPatch<HornetDamageModifierPatch>();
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
