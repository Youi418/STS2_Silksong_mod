using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「投线器」（Linecaster）：普通，1 费 / 弹药 3（升级不加弹药也不加伤），攻击 / 单体；
/// 对单个敌人造成 1 点伤害（红色工具伤害不吃力量、正常触发花芯囊/碎壳挂坠/丝速脚环减费/红槽/建筑师/速射索）；
/// 未升级：命中后按确定性战斗 RNG 分档权重随机钓出 1 条衍生鱼牌置入手牌；
/// 升级后：使用两次确定性 RNG 执行无放回加权抽样抽出 2 条绝不相同的鱼，弹出 2 选 1 界面让玩家选择 1 条加入手牌，
/// 未选中的鱼直接从战斗状态移除（不进入弃牌堆或消耗堆）；速射索重放时每轮独立依次弹出二选一界面。
/// 手牌满 10 张时选中鱼按原版规则溢入弃牌堆，不计入漫游者额外抽牌计数。
/// </summary>
public sealed class HornetLinecaster : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_linecaster";
    private const decimal BaseDamage = 1m;
    private static readonly int[] FishWeights = [13, 13, 13, 13, 9, 9, 9, 9, 6, 6];
    private static readonly int[] AllFishIndices = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    public HornetLinecaster()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    /// <summary>升级不加弹药：保持 1 费 / 弹 3（织入红槽仍为 4）。</summary>
    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null || owner.Creature.IsDead)
        {
            return;
        }

        // 线杆甩线本体动作（复用既有 Linecaster Throw 9 帧 @12 FPS 原版动作）。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            LinecasterThrowAnimName,
            vfxName: null,
            sfxPath: null,
            fps: LinecasterThrowFps);

        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        Vector2? targetOpt = HornetCombatVfx.GetCreatureCenter(cardPlay?.Target);

        // 第 3 帧（0.25s）甩出丝线与钩针，并播放甩竿钓鱼音效。
        await WaitToolTimingAsync(0.25f);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.FishingThrowSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolCastReelHook(
                originOpt.Value,
                targetOpt.Value,
                outboundDuration: 0.22f,
                holdDuration: 0.08f,
                inboundDuration: 0.20f,
                scale: 1.2f);
        }

        // 等钩针飞行 0.22s 命中目标（总计 0.47s）：提竿钓鱼音效 + 结算伤害 + 随机钓出 1 条衍生鱼。
        await WaitToolTimingAsync(0.22f);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.FishingCatchSfx);

        await ExecuteRedToolAttackAsync(this, choiceContext, cardPlay!, base.DynamicVars.Damage.BaseValue);

        if (owner.Creature.IsDead || !CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        var rng = owner.RunState.Rng.CombatCardGeneration;
        if (base.IsUpgraded)
        {
            // 升级后：确定性 RNG 无放回加权抽样 2 条不同鱼（总权重 100 → 100 - weight1）。
            int roll1 = rng.NextInt(0, 100);
            int firstIndex = PickWeightedFishIndex(roll1, AllFishIndices);
            int remainingTotal = 100 - FishWeights[firstIndex];
            List<int> remaining = new(9);
            for (int i = 0; i < FishWeights.Length; i++)
            {
                if (i != firstIndex)
                {
                    remaining.Add(i);
                }
            }

            int roll2 = rng.NextInt(0, remainingTotal);
            int secondIndex = PickWeightedFishIndex(roll2, remaining);

            CardModel firstFish = CreateFishCardByIndex(combatState, owner, firstIndex);
            CardModel secondFish = CreateFishCardByIndex(combatState, owner, secondIndex);
            List<CardModel> options = [firstFish, secondFish];
            CardModel? chosen = await CardSelectCmd.FromChooseACardScreen(
                choiceContext,
                options,
                owner,
                canSkip: false);
            if (chosen == null || !ReferenceEquals(chosen, firstFish) && !ReferenceEquals(chosen, secondFish))
            {
                chosen = firstFish;
            }

            CardModel unselected = ReferenceEquals(chosen, firstFish) ? secondFish : firstFish;
            // 未选中的鱼直接丢弃：仅从战斗状态移除，不进入弃牌堆也不进入消耗堆。
            if (!ReferenceEquals(unselected, chosen))
            {
                combatState.RemoveCard(unselected);
            }

            if (!owner.Creature.IsDead && CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding)
            {
                await CardPileCmd.AddGeneratedCardToCombat(chosen, PileType.Hand, owner);
                if (chosen.Rarity == CardRarity.Rare)
                {
                    HornetCombatVfx.PlayFishingRareCatchFlash(owner.Creature);
                }
            }
        }
        else
        {
            // 未升级：确定性战斗 RNG 按相同权重随机钓出 1 条鱼（0..99 覆盖 13%×4 + 9%×4 + 6%×2 = 100%）。
            int roll = rng.NextInt(0, 100);
            int fishIndex = PickWeightedFishIndex(roll, AllFishIndices);
            CardModel fishCard = CreateFishCardByIndex(combatState, owner, fishIndex);
            await CardPileCmd.AddGeneratedCardToCombat(fishCard, PileType.Hand, owner);
            if (fishIndex >= 8)
            {
                // 珍稀档（巨型海凝胶 / 贵妇纱虫）额外叠一圈金色星芒闪光反馈。
                HornetCombatVfx.PlayFishingRareCatchFlash(owner.Creature);
            }
        }

        // 命中后的拉扯停顿 0.08s + 卷线回拉 0.20s（保持完整 0.75s 动作节奏）。
        await WaitToolTimingAsync(0.08f);
        await WaitToolTimingAsync(0.20f);
    }

    /// <summary>按给定骰值在候选索引中按分档权重选取 1 条鱼（roll ∈ [0, 候选总权重)）。</summary>
    private static int PickWeightedFishIndex(int roll, IReadOnlyList<int> candidateIndices)
    {
        int cumulative = 0;
        for (int i = 0; i < candidateIndices.Count; i++)
        {
            int index = candidateIndices[i];
            cumulative += FishWeights[index];
            if (roll < cumulative)
            {
                return index;
            }
        }

        return candidateIndices[candidateIndices.Count - 1];
    }

    /// <summary>
    /// 按固定鱼池索引创建对应衍生鱼牌：
    /// 0 壳隐士 / 1 碎甲鳍 / 2 纺鳍 / 3 飞鳞 / 4 绿叶虫 / 5 生质埃拉 /
    /// 6 酸涎飞蚋幼虫 / 7 盐海胆 / 8 巨型海凝胶 / 9 贵妇纱虫。
    /// </summary>
    private static CardModel CreateFishCardByIndex(ICombatState combatState, Player owner, int index)
    {
        return index switch
        {
            0 => combatState.CreateCard<HornetFishShellHermit>(owner),
            1 => combatState.CreateCard<HornetFishShardfin>(owner),
            2 => combatState.CreateCard<HornetFishSpindlefin>(owner),
            3 => combatState.CreateCard<HornetFishFlinnlin>(owner),
            4 => combatState.CreateCard<HornetFishGreenleaf>(owner),
            5 => combatState.CreateCard<HornetFishPlasmella>(owner),
            6 => combatState.CreateCard<HornetFishSpitSquittle>(owner),
            7 => combatState.CreateCard<HornetFishSaltUrchin>(owner),
            8 => combatState.CreateCard<HornetFishGrandSeaGel>(owner),
            _ => combatState.CreateCard<HornetFishLadysVeil>(owner),
        };
    }

    // 升级不加伤也不加弹药：保留此方法仅为显式说明（基类默认空实现）。
    protected override void OnUpgradeRedTool()
    {
    }
}
