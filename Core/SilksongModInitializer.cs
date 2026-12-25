using System.Reflection;
using Godot.Bridge;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.CardPools;
using SilksongMod.Cards;
using SilksongMod.Characters;
using SilksongMod.Events;
using SilksongMod.Mechanics;
using SilksongMod.Patches;
using SilksongMod.Pools;
using SilksongMod.Potions;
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
            .CardKeywordOwnedByLocNamespace(
                SilkKeywords.ForcedTrueDamageStem,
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
            .Card<HornetCardPool, HornetDefend>()
            // 新大黄蜂白卡池（灵丝技能）
            .Card<HornetCardPool, HornetSilkSpear>()
            .Card<HornetCardPool, HornetSilkStorm>()
            .Card<HornetCardPool, HornetSilkBladeDash>()
            .Card<HornetCardPool, HornetCrossStitch>()
            .Card<HornetCardPool, HornetRuneRage>()
            .Card<HornetCardPool, HornetPaleNails>()
            // 新大黄蜂红卡池（Phase 3A 第一批 8 张红色工具）
            .Card<HornetCardPool, HornetStraightPin>()
            .Card<HornetCardPool, HornetThreefoldPin>()
            .Card<HornetCardPool, HornetStingShard>()
            .Card<HornetCardPool, HornetTacks>()
            .Card<HornetCardPool, HornetLongpin>()
            .Card<HornetCardPool, HornetCastReel>()
            .Card<HornetCardPool, HornetCurveclaw>()
            .Card<HornetCardPool, HornetCurvesickle>()
            // 新大黄蜂红卡池（Phase 3B 第二批 8 张红色工具）
            .Card<HornetCardPool, HornetShakraRing>()
            .Card<HornetCardPool, HornetPimpilo>()
            .Card<HornetCardPool, HornetDustpilo>()
            .Card<HornetCardPool, HornetConchDrill>()
            .Card<HornetCardPool, HornetCogworkSaw>()
            .Card<HornetCardPool, HornetWebShotWeaver>()
            .Card<HornetCardPool, HornetWebShotForge>()
            .Card<HornetCardPool, HornetWebShotArchitect>()
            // 新大黄蜂红卡池（Phase 3C 第三批 8 张红色工具收官）
            .Card<HornetCardPool, HornetDelversDrill>()
            .Card<HornetCardPool, HornetCogworkFlier>()
            .Card<HornetCardPool, HornetVoltvessel>()
            .Card<HornetCardPool, HornetRosaryCannon>()
            .Card<HornetCardPool, HornetFlintslate>()
            .Card<HornetCardPool, HornetSnareSetter>()
            .Card<HornetCardPool, HornetFleaBrew>()
            .Card<HornetCardPool, HornetPlasmiumPhial>()
            // 新大黄蜂通用基底卡池（Phase 1A 上篇）
            .Card<HornetCardPool, HornetSwiftNeedleDash>()
            .Card<HornetCardPool, HornetSwiftStep>()
            .Card<HornetCardPool, HornetSpiderClimb>()
            .Card<HornetCardPool, HornetSilkAscension>()
            .Card<HornetCardPool, HornetHunterChargeSlash>()
            .Card<HornetCardPool, HornetSylphsong>()
            // 新大黄蜂通用基底卡池（Phase 1B 下篇）
            .Card<HornetCardPool, HornetMemoryNeedolin>()
            .Card<HornetCardPool, HornetFleaCaravanMinigame>()
            .Card<HornetCardPool, HornetEverbloom>()
            .Card<HornetCardPool, HornetFarsight>()
            // 礼拜堂三大纹章专属牌（Phase 2A-1）：攻击 / 缚丝 / 蓄力斩形态 + 衍生牌灵丝球
            .Card<HornetCardPool, HornetReaperAttack>()
            .Card<HornetCardPool, HornetReaperBind>()
            .Card<HornetCardPool, HornetReaperChargeSlash>()
            .Card<HornetCardPool, HornetSilkOrb>()
            .Card<HornetCardPool, HornetWandererAttack>()
            .Card<HornetCardPool, HornetWandererBind>()
            .Card<HornetCardPool, HornetWandererChargeSlash>()
            .Card<HornetCardPool, HornetBeastAttack>()
            .Card<HornetCardPool, HornetBeastBind>()
            .Card<HornetCardPool, HornetBeastChargeSlash>()
            // Boss 掉落三大纹章专属牌（Phase 2B-1）：攻击 / 缚丝 / 蓄力斩形态
            .Card<HornetCardPool, HornetArchitectAttack>()
            .Card<HornetCardPool, HornetArchitectBind>()
            .Card<HornetCardPool, HornetArchitectChargeSlash>()
            .Card<HornetCardPool, HornetShamanAttack>()
            .Card<HornetCardPool, HornetShamanBind>()
            .Card<HornetCardPool, HornetShamanChargeSlash>()
            .Card<HornetCardPool, HornetSeafarerAttack>()
            .Card<HornetCardPool, HornetSeafarerBind>()
            .Card<HornetCardPool, HornetSeafarerChargeSlash>()
            // 第 8 大纹章【女巫纹章】专属牌（Phase 2B-2）：攻击 / 缚丝 / 蓄力斩形态
            .Card<HornetCardPool, HornetWitchAttack>()
            .Card<HornetCardPool, HornetWitchBind>()
            .Card<HornetCardPool, HornetWitchChargeSlash>()
            // 新大黄蜂蓝卡池（Phase 4A 首批 8 张蓝色工具）
            .Card<HornetCardPool, HornetPollipPouch>()
            .Card<HornetCardPool, HornetVoltFilament>()
            .Card<HornetCardPool, HornetWardingBell>()
            .Card<HornetCardPool, HornetDruidsEyes>()
            .Card<HornetCardPool, HornetSawtoothCirclet>()
            .Card<HornetCardPool, HornetWeavelight>()
            .Card<HornetCardPool, HornetInjectorBand>()
            .Card<HornetCardPool, HornetSpoolExtender>()
            // 新大黄蜂蓝卡池（Phase 4B 第二批 8 张蓝色工具，含仅衍生卡【双生爪镜】）
            .Card<HornetCardPool, HornetLongclaw>()
            .Card<HornetCardPool, HornetSaltSatchel>()
            .Card<HornetCardPool, HornetEggOfFlealia>()
            .Card<HornetCardPool, HornetMultibinder>()
            .Card<HornetCardPool, HornetClawMirror>()
            .Card<HornetCardPool, HornetTwinClawMirror>()
            .Card<HornetCardPool, HornetQuickSling>()
            .Card<HornetCardPool, HornetWispfireLantern>()
            // 新大黄蜂蓝卡池（Phase 4C 最后 7 张蓝色工具收官）
            .Card<HornetCardPool, HornetPinBadge>()
            .Card<HornetCardPool, HornetDeepPearl>()
            .Card<HornetCardPool, HornetFracturedMask>()
            .Card<HornetCardPool, HornetReserveBind>()
            .Card<HornetCardPool, HornetMemoryCrystal>()
            .Card<HornetCardPool, HornetWreathOfPurity>()
            .Card<HornetCardPool, HornetSnitchPick>()
            // 新大黄蜂黄卡池（Phase 5A 首批 6 张技能型黄色工具）
            .Card<HornetCardPool, HornetCompass>()
            .Card<HornetCardPool, HornetSilkspeedAnklets>()
            .Card<HornetCardPool, HornetScuttlebrace>()
            .Card<HornetCardPool, HornetAscendantsGrip>()
            .Card<HornetCardPool, HornetSpiderStrings>()
            .Card<HornetCardPool, HornetMagnetiteDice>()
            // 新大黄蜂黄卡池（Phase 5B 剩余 5 张能力型黄色工具收官）
            .Card<HornetCardPool, HornetBarbedBracelet>()
            .Card<HornetCardPool, HornetWeightedBelt>()
            .Card<HornetCardPool, HornetShellSatchel>()
            .Card<HornetCardPool, HornetShardPendant>()
            .Card<HornetCardPool, HornetThiefsMark>()
            // 事件 E2 任务诅咒牌【寄生诅咒】：注册进原版诅咒池以便 ModelDb 索引，但 CanBeGeneratedByModifiers = false 防入随机诅咒池
            .Card<CurseCardPool, HornetParasiteCurse>()
            .Relic<HornetRelicPool, HornetBaseRelic>()
            .Relic<HornetRelicPool, WeaverSpindle>()
            .Relic<HornetRelicPool, HornetHunterCrest>()
            // 礼拜堂三大纹章（Event 稀有度，仅事件/控制台获取）
            .Relic<HornetRelicPool, HornetReaperCrest>()
            .Relic<HornetRelicPool, HornetWandererCrest>()
            .Relic<HornetRelicPool, HornetBeastCrest>()
            // Boss 掉落纹章（Event 稀有度）：建筑师改为第 2 层事件「建筑师教堂」获取，Boss 掉落仅留萨满与远航者
            .Relic<HornetRelicPool, HornetArchitectCrest>()
            .Relic<HornetRelicPool, HornetShamanCrest>()
            .Relic<HornetRelicPool, HornetSeafarerCrest>()
            // 第 8 大纹章【女巫纹章】（Event 稀有度，事件 E2 寄生手术交付获取）
            .Relic<HornetRelicPool, HornetWitchCrest>()
            // 首战可选遗物【畸芽】（Event 稀有度，整局第 1 场战斗后由织者纺锤追加 1 次可选奖励）
            .Relic<HornetRelicPool, HornetTwistedBudRelic>()
            .Relic<HornetRelicPool, HornetDebugFullSilkRelic>() // TODO(TEMP-TEST): 仅测试用临时遗物，验收后移除
            // 大黄蜂专属遗物池（Phase 6A）：5 件常规/稀有/Boss 遗物 + 3 件战后收集叠加遗物
            .Relic<HornetRelicPool, HornetDriftersCloakRelic>()
            .Relic<HornetRelicPool, HornetPlasmiumGlandRelic>()
            .Relic<HornetRelicPool, HornetMagmaBellRelic>()
            .Relic<HornetRelicPool, HornetMagnetiteBroochRelic>()
            .Relic<HornetRelicPool, HornetTreasureTrackerRelic>()
            .Relic<HornetRelicPool, HornetMaskShardRelic>()
            .Relic<HornetRelicPool, HornetSpoolFragmentRelic>()
            .Relic<HornetRelicPool, HornetSilkHeartRelic>()
            // 大黄蜂专属商店/Boss 遗物与事件纹章（Phase 6B）：忆境纪念盒 / 蜕形纹章
            .Relic<HornetRelicPool, HornetMemoryLocketRelic>()
            .Relic<HornetRelicPool, HornetVesticrestRelic>()
            // 大黄蜂专属药水池（Phase 6A）：3 瓶专属药水
            .Potion<HornetPotionPool, HornetRosaryStringPotion>()
            .Potion<HornetPotionPool, HornetShardBundlePotion>()
            .Potion<HornetPotionPool, HornetMossberryStewPotion>()
            // 小黄蜂专属状态 Power：空中 / 蓄力 / 身位 / 朝左 / 朝右 / 猎手专注
            .Power<AirbornePower>()
            .Power<ChargingPower>()
            .Power<LittleHornetPositionPower>()
            .Power<FacingLeftPower>()
            .Power<FacingRightPower>()
            .Power<HunterFocusPower>()
            // 新大黄蜂专属状态 Power：猎手专注 / 弹反 / 燃烧符文
            .Power<HornetHunterFocusPower>()
            .Power<HornetParryPower>()
            .Power<HornetBurningRunePower>()
            .Power<HornetSwiftStepPower>()
            .Power<HornetSylphsongPower>()
            .Power<HornetEverbloomPower>()
            .Power<HornetFarsightPower>()
            // 礼拜堂三大纹章回合缚丝 Power
            .Power<HornetReaperBindPower>()
            .Power<HornetWandererBindPower>()
            .Power<HornetBeastBindPower>()
            // Boss 掉落纹章回合缚丝 Power
            .Power<HornetShamanBindPower>()
            .Power<HornetSeafarerBindPower>()
            // 女巫纹章专属负面状态【扭曲根须】
            .Power<HornetTwistedRootsPower>()
            // 红色工具专属状态（Phase 3A）：空中锋刺 / 钉刺
            .Power<HornetStingShardPower>()
            .Power<HornetTacksPower>()
            // 红色工具专属状态（Phase 3B）：盐蚀
            .Power<HornetSaltErosionPower>()
            // 红色工具专属状态（Phase 3C）：燧石烈焰 / 陷阱 / 跳蚤秘酿 / 生质护甲 / 生质过载
            .Power<HornetFlintstonePower>()
            .Power<HornetSnarePower>()
            .Power<HornetFleaBrewPower>()
            .Power<HornetPlasmiumArmorPower>()
            .Power<HornetPlasmiumOverloadPower>()
            // 蓝色工具专属状态（Phase 4A）：花毒 / 花芯囊 / 伏特丝 / 护佑钟 / 双瞳 / 锯齿环 / 织光仪 / 注丝套针 / 丝轴延展器
            .Power<HornetPollipPoisonPower>()
            .Power<HornetPollipPouchPower>()
            .Power<HornetVoltFilamentPower>()
            .Power<HornetWardingBellPower>()
            .Power<HornetDruidsEyesPower>()
            .Power<HornetSawtoothCircletPower>()
            .Power<HornetWeavelightPower>()
            .Power<HornetInjectorBandPower>()
            .Power<HornetSpoolExtenderPower>()
            // 蓝色工具专属状态（Phase 4B）：长爪 / 盐袋 / 蚤母卵 / 多重缚丝器 / 爪镜 / 速射索 / 灵火提灯
            .Power<HornetLongclawPower>()
            .Power<HornetSaltSatchelPower>()
            .Power<HornetEggOfFlealiaPower>()
            .Power<HornetMultibinderPower>()
            .Power<HornetClawMirrorPower>()
            .Power<HornetQuickSlingPower>()
            .Power<HornetWispfireLanternPower>()
            // 蓝色工具专属状态（Phase 4C）：针徽 / 深海珍珠 / 裂痕面具 / 记忆晶石 / 撬赃钩
            .Power<HornetPinBadgePower>()
            .Power<HornetDeepPearlPower>()
            .Power<HornetFracturedMaskPower>()
            .Power<HornetMemoryCrystalPower>()
            .Power<HornetSnitchPickPower>()
            // 黄色工具专属状态（Phase 5A）：磁石偏转
            .Power<HornetMagnetiteDeflectPower>()
            // 黄色工具专属状态（Phase 5B）：棘刺手环 / 负重环带 / 壳囊 / 碎壳挂坠 / 窃贼印记
            .Power<HornetBarbedBraceletPower>()
            .Power<HornetWeightedBeltPower>()
            .Power<HornetShellSatchelPower>()
            .Power<HornetShardPendantPower>()
            .Power<HornetThiefsMarkPower>()
            // 事件 E1 · 织巢礼拜堂（仅注册到第 1 层事件池：Overgrowth 默认 Act 1 与 Underdocks 变体 Act 1）
            .ActEvent<Overgrowth, HornetWeaverChapelEvent>()
            .ActEvent<Underdocks, HornetWeaverChapelEvent>()
            // 事件 E2 接取 · 重生仪式（Act 1 & Act 2：Overgrowth / Underdocks / Hive）
            .ActEvent<Overgrowth, HornetParasiteCurseEvent>()
            .ActEvent<Underdocks, HornetParasiteCurseEvent>()
            .ActEvent<Hive, HornetParasiteCurseEvent>()
            // 事件 E2 交付 · 寄生手术（Act 1 / Act 2 / Act 3 全层事件池）
            .ActEvent<Overgrowth, HornetParasitePurifyEvent>()
            .ActEvent<Underdocks, HornetParasitePurifyEvent>()
            .ActEvent<Hive, HornetParasitePurifyEvent>()
            .ActEvent<Glory, HornetParasitePurifyEvent>()
            // 事件 E3 · 阿特拉织巢·伊娃（Act 1 / Act 2 / Act 3 全层事件池）
            .ActEvent<Overgrowth, HornetEvaAtlaEvent>()
            .ActEvent<Underdocks, HornetEvaAtlaEvent>()
            .ActEvent<Hive, HornetEvaAtlaEvent>()
            .ActEvent<Glory, HornetEvaAtlaEvent>()
            // 事件 E4 · 建筑师教堂（第 2 章 Hive 专属事件）
            .ActEvent<Hive, HornetArchitectChapelEvent>()
            // 事件 E5 · 萨满教堂（第 2 章 Hive 专属事件）
            .ActEvent<Hive, HornetShamanChapelEvent>()
            .Apply();

        // 阶段 B：订阅空间系统预留的单次生命损失事件（碰撞 10 点固定伤害清零猎手专注）。
        LittleHornetSpatialRules.SingleHpLossNotified -= HunterFocusRules.OnSingleHpLossNotified;
        LittleHornetSpatialRules.SingleHpLossNotified += HunterFocusRules.OnSingleHpLossNotified;

        // 齿轮蜂命中联动：【花芯囊】通过事件为齿轮蜂合计伤害追加【花毒】。
        HornetCogflyManager.OnCogflyDamagedEnemy -= HornetPollipPouchPower.HandleCogflyDamagedEnemyAsync;
        HornetCogflyManager.OnCogflyDamagedEnemy += HornetPollipPouchPower.HandleCogflyDamagedEnemyAsync;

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
        hornetRulePatcher.RegisterPatch<HornetSeafarerTrueDamagePatch>();
        hornetRulePatcher.RegisterPatch<HornetWeightedBeltBlockGeneratedCardsPatch>();
        hornetRulePatcher.RegisterPatch<HornetWeightedBeltBlockEnemyDiscardPatch>();
        hornetRulePatcher.RegisterPatch<HornetMagmaBellPreventLoseMaxHpPatch>();
        hornetRulePatcher.RegisterPatch<HornetRelicInventoryAnimateRedirectPatch>();
        hornetRulePatcher.RegisterPatch<HornetMerchantShopPatch>();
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

        System.AppDomain.CurrentDomain.ProcessExit -= OnProcessExitReleaseCaches;
        System.AppDomain.CurrentDomain.ProcessExit += OnProcessExitReleaseCaches;

        Log.Info("[SilksongMod] 模组加载成功！");
    }

    private static void OnProcessExitReleaseCaches(object? sender, System.EventArgs e)
    {
        Vfx.HornetCombatVfx.ReleaseCachedResources();
        Mechanics.HornetCogflyManager.ReleaseCachedAssets();
        Characters.HornetCreatureVisuals.ReleaseCachedAssets();
        Audio.HornetCombatAudio.ReleaseCachedStreams();
        Patches.HornetCardVisuals.ReleaseCachedResources();
    }
}
