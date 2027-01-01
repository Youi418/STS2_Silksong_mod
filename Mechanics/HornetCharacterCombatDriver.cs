using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Cards;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Relics;
using STS2RitsuLib.Combat.SecondaryResources;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂（Hornet）角色本体级非遗物战斗驱动器：
/// - 为每名 <c>player.Character is ISilksongHornetCharacter</c> 的玩家提供 1 个随 Player 生命周期存在的实例；
/// - 由 <see cref="Patches.HornetCombatDriverInjectionPatch"/> / <see cref="Patches.HornetRunDriverInjectionPatch"/>
///   注入 <c>CombatState.IterateHookListeners()</c> 与 <c>RunState.IterateHookListeners()</c>；
///   RitsuLib 的 <c>SecondaryResourceHook</c> 通过 <c>CombatState.IterateHookListeners()</c> 收集监听器，
///   因此本驱动器同时自动进入副资源监听列表，完全绕过遗物禁用/融化过滤；
/// - 统一承接原挂在 WeaverSpindle / HornetUpgradedWeaverSpindle / 8 枚 Hornet*Crest 上的全部核心战斗钩子：
///   织针产丝、受击底线、齿轮蜂协同与回合末攻击、猎手专注、收割者无限丝/加费/灵魂挥霍、漫游者疾风连斩与免费快刀、
///   女巫根须、建筑师金币/返费/空匣补抽、萨满法术共鸣、织者圣纺锤佩戴回手等；
/// - 当前激活纹章统一经 <see cref="HornetCrestRules.GetActiveCrest"/> 解析，不过滤 <c>IsMelted</c>/<c>Disabled</c>；
/// - 所有状态按 Player 实例隔离，全部判断仅依赖同步战斗状态，联机各端 100% 确定性一致。
/// </summary>
public sealed class HornetCharacterCombatDriver : AbstractModel, ISecondaryResourceHookListener
{
    private const int NeedleAttacksPerOrb = 3;
    private const decimal GoldGainMultiplier = 1.3m;
    private const float EnergyRefundChance = 0.30f;
    private const decimal PassiveRootsPerEnemy = 1m;
    private const float HurtPhysicalSfxGainOffsetDb = -2f;
    private const float HurtVoiceSfxGainOffsetDb = -4f;
    private const ulong HurtPresentationAudioThrottleMs = 80;

    private static readonly ConditionalWeakTable<Player, HornetCharacterCombatDriver> Drivers = new();
    private static readonly Dictionary<ulong, bool> PlayedToolThisTurn = new();

    // ModelDb 规范原型无归属玩家；可变战斗实例在 GetOrCreate 中绑定具体 Player。
    private Player _player = null!;

    // 受击演出聚合状态
    private bool _inIncomingEnemyAttack;
    private bool _pendingHurtPresentation;
    private int _nextHurtVoiceIndex;
    private ulong _lastHurtPresentationAudioTicksMs;

    // 收割者·灵魂收割进度（0/1/2）
    private int _soulHarvestCounter;

    // 萨满·法术共鸣本场层数
    private int _resonanceStacks;

    // 漫游者·疾风连斩回合状态
    private int _wandererExtraDrawsThisTurn;
    private int _wandererFreeNeedleCharges;
    private bool _wandererInPlayerTurn;
    private bool _evaluatingOriginalCost;

    // 建筑师·空匣红工具自动弃置状态
    private int _architectAutoDiscardThisTurn;
    private bool _architectAutoDiscardProcessing;

    // 织者圣纺锤·佩戴回手防重入
    private bool _restoringWornBind;

    /// <summary>供 ModelDb 扫描/克隆使用的无参构造（运行期实例经 <see cref="GetOrCreate"/> 克隆后绑定 Player）。</summary>
    public HornetCharacterCombatDriver()
    {
    }

    public override bool ShouldReceiveCombatHooks => true;

    // ===== 查找入口 =====

    public static HornetCharacterCombatDriver? TryGet(Player? player)
    {
        if (player == null)
        {
            return null;
        }

        return Drivers.TryGetValue(player, out HornetCharacterCombatDriver? driver) ? driver : null;
    }

    public static HornetCharacterCombatDriver GetOrCreate(Player player)
    {
        if (Drivers.TryGetValue(player, out HornetCharacterCombatDriver? existing))
        {
            return existing;
        }

        // 通过 ModelDb 中的规范原型克隆可变实例（不能直接 new，避免 DuplicateModelException）。
        ModelId id = ModelDb.GetId(typeof(HornetCharacterCombatDriver));
        HornetCharacterCombatDriver? prototype = ModelDb.GetByIdOrNull<HornetCharacterCombatDriver>(id)
                                                 ?? new HornetCharacterCombatDriver();
        var driver = (HornetCharacterCombatDriver)prototype.MutableClone();
        driver._player = player;
        Drivers.Add(player, driver);
        return driver;
    }

    public static IEnumerable<HornetCharacterCombatDriver> GetForCombat(ICombatState combatState)
    {
        if (combatState?.Players == null)
        {
            yield break;
        }

        foreach (Player player in combatState.Players)
        {
            if (player != null
                && player.IsActiveForHooks
                && player.Character is ISilksongHornetCharacter)
            {
                yield return GetOrCreate(player);
            }
        }
    }

    public static IEnumerable<HornetCharacterCombatDriver> GetForRun(MegaCrit.Sts2.Core.Runs.IRunState runState)
    {
        if (runState?.Players == null)
        {
            yield break;
        }

        foreach (Player player in runState.Players)
        {
            if (player != null
                && player.IsActiveForHooks
                && player.Character is ISilksongHornetCharacter)
            {
                yield return GetOrCreate(player);
            }
        }
    }

    // ===== 供遗物显示/卡牌查询的静态状态访问 =====

    public static bool HasPlayedToolThisTurn(Player? player)
    {
        return player != null
               && PlayedToolThisTurn.TryGetValue(player.NetId, out bool played)
               && played;
    }

    private static void SetPlayedToolThisTurn(Player? player, bool played)
    {
        if (player == null)
        {
            return;
        }

        if (played)
        {
            PlayedToolThisTurn[player.NetId] = true;
        }
        else
        {
            PlayedToolThisTurn.Remove(player.NetId);
        }
    }

    public static int GetSoulHarvestCounter(Player? player)
    {
        return TryGet(player)?._soulHarvestCounter ?? 0;
    }

    public static int GetShamanResonanceStacks(Player? player)
    {
        return TryGet(player)?._resonanceStacks ?? 0;
    }

    public static int GetWandererBonusHitCount(Player? player)
    {
        HornetCharacterCombatDriver? driver = TryGet(player);
        return driver == null ? 0 : driver._wandererExtraDrawsThisTurn / HornetWandererCrest.ExtraDrawsPerBonusHit;
    }

    public static int GetWandererFreeNeedleCharges(Player? player)
    {
        return TryGet(player)?._wandererFreeNeedleCharges ?? 0;
    }

    private bool IsUpgradedSpindleOwned => _player?.GetRelic<HornetUpgradedWeaverSpindle>() != null;

    private HornetCrestRelic? ActiveCrest => HornetCrestRules.GetActiveCrest(_player);

    private void ResetCombatTransientState()
    {
        _inIncomingEnemyAttack = false;
        _pendingHurtPresentation = false;
        _nextHurtVoiceIndex = 0;
        _lastHurtPresentationAudioTicksMs = 0;
        _soulHarvestCounter = 0;
        _resonanceStacks = 0;
        _wandererExtraDrawsThisTurn = 0;
        _wandererFreeNeedleCharges = 0;
        _wandererInPlayerTurn = false;
        _evaluatingOriginalCost = false;
        _architectAutoDiscardThisTurn = 0;
        _architectAutoDiscardProcessing = false;
        _restoringWornBind = false;
        SetPlayedToolThisTurn(_player, false);
    }

    private void NotifyCrestDisplays()
    {
        _player?.GetRelic<HornetReaperCrest>()?.NotifySoulHarvestChanged();
        _player?.GetRelic<HornetShamanCrest>()?.NotifyResonanceChanged();
        _player?.GetRelic<HornetWandererCrest>()?.SyncCombatDisplay();
        _player?.GetRelic<HornetHunterCrest>()?.NotifyFocusChanged();
    }

    // ===== 战斗起止与回合生命周期 =====

    public override async Task BeforeCombatStart()
    {
        if (_player == null)
        {
            return;
        }

        WeaverSpindle? spindle = _player.GetRelic<WeaverSpindle>();
        spindle?.InvalidateActiveCrestCache();
        ResetCombatTransientState();

        SilkResource.ResetSilk(_player, this);
        HornetCombatRules.ClearCombatTracking(_player);
        HornetHunterFocusRules.ClearTurnState(_player);
        if (!SilksongModSettings.HighCeilingMode
            && _player.GetRelic<HornetHunterCrest>() is { FocusHits: > HornetHunterFocusRules.StandardFocusCap } hunterCrest)
        {
            hunterCrest.FocusHits = HornetHunterFocusRules.StandardFocusCap;
        }

        HornetSeafarerAttack.ResetCombatCounter(_player);
        HornetThiefsMarkPower.ClearCombatGoldTracking(_player);
        HornetCogflyManager.ClearForPlayer(_player);
        HornetPlasmiumRules.ClearForPlayer(_player);
        HornetSilkTiedRules.ClearForPlayer(_player);
        SilksongMod.Vfx.HornetCombatVfx.ClearAllPersistentMarkers();

        HornetCrestRules.SyncPlayerCrestState(_player);
        HornetCreatureVisuals.TryCancelDeathForCreature(_player.Creature);
        HornetCreatureVisuals.PreloadForPlayerDeck(_player);
        await HornetHunterFocusRules.SyncFocusPowerAsync(_player);
        NotifyCrestDisplays();
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        if (_player == null)
        {
            return Task.CompletedTask;
        }

        WeaverSpindle? spindle = _player.GetRelic<WeaverSpindle>();
        spindle?.InvalidateActiveCrestCache();
        ResetCombatTransientState();

        HornetAbyssalDivePower.RestoreVisualFor(_player.Creature);
        SilkResource.ResetSilk(_player, this);
        HornetCombatRules.ClearCombatTracking(_player);
        HornetHunterFocusRules.ClearTurnState(_player);
        HornetSeafarerAttack.ResetCombatCounter(_player);
        HornetThiefsMarkPower.ClearCombatGoldTracking(_player);
        HornetCogflyManager.ClearForPlayer(_player);
        HornetCogflyManager.ReleaseCachedAssets();
        HornetPlasmiumRules.ClearForPlayer(_player);
        HornetSilkTiedRules.ClearForPlayer(_player);
        SilksongMod.Vfx.HornetCombatVfx.ReleaseCachedResources();
        HornetCreatureVisuals.ReleaseCachedAssets();
        HornetCombatAudio.ReleaseCachedStreams();
        SilksongMod.Patches.HornetCardVisuals.RefreshPollipTintsForPlayer(_player);

        // 猎手专注战后封顶 8 层（即便当前激活的是其他纹章，已持有的猎手纹章数据同样封顶）。
        HornetHunterCrest? hunter = _player.GetRelic<HornetHunterCrest>();
        if (hunter != null && hunter.FocusHits > HornetHunterFocusRules.MaxRetainedAfterCombat)
        {
            hunter.FocusHits = HornetHunterFocusRules.MaxRetainedAfterCombat;
        }

        HornetCrestRules.SyncPlayerCrestState(_player);
        HornetCreatureVisuals.TryCancelDeathForCreature(_player.Creature);
        NotifyCrestDisplays();
        spindle?.RunPostCombatRewards(room);
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _player != null)
        {
            SetPlayedToolThisTurn(_player, false);
            _wandererExtraDrawsThisTurn = 0;
            _wandererFreeNeedleCharges = 0;
            _wandererInPlayerTurn = true;
            _architectAutoDiscardThisTurn = 0;
            _player.GetRelic<HornetWandererCrest>()?.SyncCombatDisplay();
        }

        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || _player == null)
        {
            return;
        }

        SetPlayedToolThisTurn(_player, false);
        await HornetCogflyManager.ExecuteTurnEndAsync(choiceContext, _player);

        _wandererExtraDrawsThisTurn = 0;
        _wandererFreeNeedleCharges = 0;
        _wandererInPlayerTurn = false;
        _player.GetRelic<HornetWandererCrest>()?.SyncCombatDisplay();
    }

    public override async Task AfterEnergyReset(Player player)
    {
        if (_player == null
            || player != _player
            || !SilksongModSettings.HighCeilingMode
            || !CombatManager.Instance.IsInProgress
            || ActiveCrest is not HornetReaperCrest reaper)
        {
            return;
        }

        int bonusEnergy = Math.Min(3, SilkResource.GetSilk(_player) / 10);
        if (bonusEnergy > 0)
        {
            reaper.Flash();
            await PlayerCmd.GainEnergy(bonusEnergy, _player);
        }
    }

    // ===== 出牌、抽牌与换堆里程碑 =====

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (_player == null || cardPlay?.Card == null || cardPlay.Player != _player)
        {
            return;
        }

        CardModel card = cardPlay.Card;

        // 1) 织者纺锤基础规则：工具牌追踪 / 织针产丝 / 猎手专注叠层与双倍专注消费。
        if (card is HornetRedToolCard or HornetBlueToolCard or HornetYellowToolCard)
        {
            SetPlayedToolThisTurn(_player, true);
        }

        bool isNeedleAttack = card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card);
        if (isNeedleAttack)
        {
            await SilkResource.GainSilk(_player, SilkResource.NeedleAttackSilkGain, card);
        }

        if ((isNeedleAttack || card is HornetCrestChargeSlashCard)
            && HornetHunterFocusRules.GetActiveHunterCrest(_player) != null)
        {
            await HornetHunterFocusRules.AddFocusHitAsync(_player, card);
        }

        bool isFocusBoostedCard = isNeedleAttack || card is HornetCrestChargeSlashCard;
        if (isFocusBoostedCard
            && cardPlay.IsLastInSeries
            && HornetHunterFocusRules.IsDoubleFocusPending(_player))
        {
            HornetHunterFocusRules.ConsumeDoubleFocus(_player);
        }

        // 2) 当前激活纹章的出牌级被动。
        HornetCrestRelic? activeCrest = ActiveCrest;
        if (activeCrest is HornetReaperCrest reaper)
        {
            if (card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card))
            {
                _soulHarvestCounter++;
                bool spawnOrb = _soulHarvestCounter >= NeedleAttacksPerOrb;
                if (spawnOrb)
                {
                    _soulHarvestCounter = 0;
                }

                reaper.NotifySoulHarvestChanged();
                if (spawnOrb)
                {
                    await HornetReaperBindPower.AddSilkOrbToHandAsync(_player);
                }
            }
        }
        else if (activeCrest is HornetWitchCrest)
        {
            if (card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card))
            {
                ICombatState? combatState = _player.Creature?.CombatState;
                IReadOnlyList<Creature>? enemies = combatState?.HittableEnemies;
                if (enemies != null)
                {
                    foreach (Creature enemy in enemies)
                    {
                        if (enemy == null || enemy.IsDead || !enemy.CanReceivePowers)
                        {
                            continue;
                        }

                        await PowerCmd.Apply<HornetTwistedRootsPower>(
                            choiceContext,
                            enemy,
                            PassiveRootsPerEnemy,
                            _player.Creature,
                            card);
                    }
                }
            }
        }
        else if (activeCrest is HornetArchitectCrest)
        {
            if (card.IsMutable
                && card.Owner == _player
                && HornetCrestRules.IsCardWovenInColor(_player, card, HornetSlotColor.Red))
            {
                int energySpent = cardPlay.Resources.EnergySpent;
                if (energySpent > 0
                    && _player.RunState.Rng.CombatCardSelection.NextFloat() < EnergyRefundChance)
                {
                    await PlayerCmd.GainEnergy(energySpent, _player);
                }
            }
        }
        else if (activeCrest is HornetWandererCrest wanderer)
        {
            if (_wandererFreeNeedleCharges > 0
                && cardPlay.PlayIndex == 0
                && !cardPlay.IsAutoPlay
                && cardPlay.Player == _player
                && card.Type == CardType.Attack
                && !card.EnergyCost.CostsX
                && SilkKeywords.IsHornetNeedle(card)
                && card.IsMutable
                && card.Owner == _player
                && CombatManager.Instance.IsInProgress
                && HasBaseOrPreDiscountEnergyCost(card))
            {
                _wandererFreeNeedleCharges--;
                wanderer.SyncCombatDisplay();
            }
        }
        else if (activeCrest is HornetShamanCrest shaman)
        {
            if (SilksongModSettings.HighCeilingMode
                && cardPlay.Player == _player
                && card.Owner == _player
                && HornetCrestRules.IsSilkSkillCard(card)
                && CombatManager.Instance.IsInProgress
                && _resonanceStacks < int.MaxValue)
            {
                _resonanceStacks++;
                shaman.NotifyResonanceChanged();
            }
        }

        // 3) 织者圣纺锤【佩戴】：打出缚丝后、引擎归堆前腾出手牌位置。
        if (IsUpgradedSpindleOwned
            && cardPlay.Player == _player
            && cardPlay.Card is HornetCrestBindCard bindCard
            && !bindCard.IsReserveBindTemp
            && CombatManager.Instance.IsInProgress
            && !CombatManager.Instance.IsOverOrEnding)
        {
            await HornetWornRules.EnsureHandRoomForWornAsync(_player);
        }
    }

    public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (_player == null
            || card == null
            || card.Owner != _player
            || !CombatManager.Instance.IsInProgress)
        {
            return Task.CompletedTask;
        }

        // 织者纺锤通用（寄生诅咒截断 + 系丝联动）与当前激活纹章抽牌被动。
        return HandleCardDrawnGenericAsync(choiceContext, card, fromHandDraw);
    }

    private async Task HandleCardDrawnGenericAsync(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card is HornetParasiteCurse)
        {
            await ClampSilkAndRefreshAsync();
        }

        await HornetSilkTiedRules.HandleCardDrawnAsync(choiceContext, _player, card);

        HornetCrestRelic? activeCrest = ActiveCrest;
        if (activeCrest is HornetWandererCrest wanderer
            && _wandererInPlayerTurn
            && !fromHandDraw
            && CombatManager.Instance.IsInProgress)
        {
            CountWandererExtraDraw(wanderer);
        }
        else if (activeCrest is HornetArchitectCrest
                 && SilksongModSettings.HighCeilingMode
                 && !_architectAutoDiscardProcessing
                 && card is HornetRedToolCard { CurrentAmmo: <= 0 } tool
                 && CombatManager.Instance.IsInProgress
                 && !CombatManager.Instance.IsOverOrEnding)
        {
            await AutoDiscardEmptyRedToolsAsync(choiceContext, tool);
        }
    }

    public override async Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (_player == null || card == null || card.Owner != _player || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        // 1) 寄生诅咒进/离手牌：截断超额灵丝并刷新上限显示。
        if (card is HornetParasiteCurse)
        {
            bool touchedHand = oldPileType == PileType.Hand || card.Pile?.Type == PileType.Hand;
            if (touchedHand)
            {
                await ClampSilkAndRefreshAsync();
            }
        }

        // 2) 织者圣纺锤【佩戴】：因弃置/消耗/洗回等离开手牌时立即拉回。
        if (!_restoringWornBind
            && IsUpgradedSpindleOwned
            && card is HornetCrestBindCard bindCard
            && !bindCard.IsReserveBindTemp
            && CombatManager.Instance.IsInProgress
            && !CombatManager.Instance.IsOverOrEnding)
        {
            PileType? pileType = card.Pile?.Type;
            if (pileType is not (PileType.Hand or PileType.Play) && pileType != null)
            {
                _restoringWornBind = true;
                try
                {
                    if (await HornetWornRules.EnsureHandRoomForWornAsync(_player))
                    {
                        await CardPileCmd.Add(card, PileType.Hand, CardPilePosition.Bottom);
                    }
                }
                finally
                {
                    _restoringWornBind = false;
                }
            }
        }

        // 3) 漫游者：弃牌堆召回手牌计入疾风连斩过牌段数。
        if (ActiveCrest is HornetWandererCrest wanderer
            && _wandererInPlayerTurn
            && oldPileType == PileType.Discard
            && card.Pile?.Type == PileType.Hand
            && clonedBy == null
            && CombatManager.Instance.IsInProgress)
        {
            CountWandererExtraDraw(wanderer);
        }
    }

    private async Task ClampSilkAndRefreshAsync()
    {
        if (_player == null)
        {
            return;
        }

        await SecondaryResourceCmd.ClampToMax(_player, SilkResource.Id, this);
        SilkResource.NotifyMaxAmountChanged(_player);
    }

    private void CountWandererExtraDraw(HornetWandererCrest wanderer)
    {
        _wandererExtraDrawsThisTurn++;
        if (_wandererExtraDrawsThisTurn % HornetWandererCrest.ExtraDrawsPerBonusHit == 0)
        {
            _wandererFreeNeedleCharges++;
        }

        wanderer.SyncCombatDisplay();
    }

    private async Task AutoDiscardEmptyRedToolsAsync(PlayerChoiceContext choiceContext, HornetRedToolCard firstCard)
    {
        _architectAutoDiscardProcessing = true;
        try
        {
            int deckTotal = Math.Max(1, _player.Deck.Cards.Count);
            int allowance = Math.Max(0, deckTotal - _architectAutoDiscardThisTurn);
            int processed = 0;
            CardModel? current = firstCard;
            while (processed < allowance
                   && current is HornetRedToolCard { CurrentAmmo: <= 0 }
                   && current.Owner == _player
                   && current.Pile?.Type == PileType.Hand
                   && _player.Creature != null
                   && !_player.Creature.IsDead
                   && CombatManager.Instance.IsInProgress
                   && !CombatManager.Instance.IsOverOrEnding
                   && ActiveCrest is HornetArchitectCrest)
            {
                await CardCmd.Discard(choiceContext, current);
                _architectAutoDiscardThisTurn++;
                processed++;
                if (processed >= allowance)
                {
                    break;
                }

                IEnumerable<CardModel> drawn = await CardPileCmd.Draw(choiceContext, 1m, _player);
                CardModel? next = null;
                if (drawn != null)
                {
                    foreach (CardModel card in drawn)
                    {
                        if (card != null)
                        {
                            next = card;
                            break;
                        }
                    }
                }

                current = next;
            }
        }
        finally
        {
            _architectAutoDiscardProcessing = false;
        }
    }

    // ===== 费用 / 关键词 / 打出结果去向（漫游者免费快刀 + 圣纺锤佩戴）=====

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (_evaluatingOriginalCost
            || _player == null
            || _wandererFreeNeedleCharges <= 0
            || !CombatManager.Instance.IsInProgress
            || ActiveCrest is not HornetWandererCrest
            || card == null
            || !card.IsMutable
            || card.Owner != _player
            || card.Type != CardType.Attack
            || card.EnergyCost.CostsX
            || !SilkKeywords.IsHornetNeedle(card)
            || originalCost < 1m)
        {
            return false;
        }

        modifiedCost = 0m;
        return true;
    }

    private bool HasBaseOrPreDiscountEnergyCost(CardModel card)
    {
        _evaluatingOriginalCost = true;
        try
        {
            return card.EnergyCost.GetWithModifiers(CostModifiers.All) >= 1;
        }
        finally
        {
            _evaluatingOriginalCost = false;
        }
    }

    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (_player == null
            || !IsUpgradedSpindleOwned
            || card == null
            || !ReferenceEquals(card.Owner, _player)
            || card is not HornetCrestBindCard)
        {
            return false;
        }

        bool changed = keywords.Add(CardKeyword.Innate);
        changed |= keywords.Add(CardKeyword.Retain);
        changed |= keywords.Add(SilkKeywords.WornKeyword);
        return changed;
    }

    public override CardLocation ModifyCardPlayResultLocation(
        CardModel card,
        bool isAutoPlay,
        ResourceInfo resources,
        CardLocation cardLocation)
    {
        if (_player != null
            && IsUpgradedSpindleOwned
            && card != null
            && ReferenceEquals(card.Owner, _player)
            && ReferenceEquals(cardLocation.player, _player)
            && card is HornetCrestBindCard
            && !(card is HornetCrestBindCard tempBind && tempBind.IsReserveBindTemp)
            && cardLocation.pileType is PileType.Discard or PileType.Exhaust)
        {
            return new CardLocation(cardLocation.player, PileType.Hand, CardPilePosition.Bottom);
        }

        return cardLocation;
    }

    // ===== 伤害修正：红工具免疫力量、猎手专注、萨满法术共鸣 =====

    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (_player?.Creature == null
            || dealer != _player.Creature
            || !props.IsPoweredAttack())
        {
            return 0m;
        }

        bool isRedTool = cardSource is HornetRedToolCard redTool
                         && redTool.IsMutable
                         && redTool.Owner == _player;
        // 标准模式：漫游者全局力敏免疫（定向抵消力量加算）；高上限模式取消免疫。
        bool wandererStrengthImmunity = !SilksongModSettings.HighCeilingMode
                                        && ActiveCrest is HornetWandererCrest;
        if (!isRedTool && !wandererStrengthImmunity)
        {
            return 0m;
        }

        StrengthPower? strength = dealer.GetPower<StrengthPower>();
        if (strength == null || strength.Amount == 0)
        {
            return 0m;
        }

        return -strength.Amount;
    }

    /// <summary>
    /// 标准模式下漫游者纹章恢复全局敏捷免疫：定向抵消持有者格挡受到的敏捷加算（含漫游者缚丝）；
    /// 高上限模式正常受敏捷正负面影响。
    /// </summary>
    public override decimal ModifyBlockAdditive(
        Creature target,
        decimal amount,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (SilksongModSettings.HighCeilingMode
            || _player?.Creature == null
            || target != _player.Creature
            || !props.IsPoweredCardOrMonsterMoveBlock()
            || ActiveCrest is not HornetWandererCrest)
        {
            return 0m;
        }

        DexterityPower? dexterity = target.GetPower<DexterityPower>();
        return dexterity != null && dexterity.Amount != 0 ? -dexterity.Amount : 0m;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (_player == null)
        {
            return 1m;
        }

        HornetCrestRelic? activeCrest = ActiveCrest;
        if (activeCrest is HornetHunterCrest hunter)
        {
            if (cardSource?.Owner != _player || !HornetCrestRules.IsFocusBoostedCard(cardSource))
            {
                return 1m;
            }

            bool doubleFocus = HornetHunterFocusRules.IsDoubleFocusPending(_player);
            return HornetHunterFocusRules.GetFocusMultiplier(hunter.FocusHits, doubleFocus);
        }

        if (activeCrest is HornetShamanCrest shaman)
        {
            if (cardSource == null
                || !cardSource.IsMutable
                || cardSource.Owner != _player
                || !HornetCrestRules.IsSilkSkillCard(cardSource))
            {
                return 1m;
            }

            decimal multiplier = 1m + shaman.CurrentSilkSkillBonusMultiplier;
            if (_player.Creature != null && _player.Creature.GetPower<HornetVoltFilamentPower>() != null)
            {
                multiplier += HornetVoltFilamentPower.DamageBonusMultiplier;
            }

            return multiplier;
        }

        return 1m;
    }

    // ===== 受击底线、生质护甲追踪、受击演出聚合与猎手掉血减半 =====

    public override decimal ModifyHpLostBeforeOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (timing == DamagePreviewTiming.None
            && _player?.Creature != null
            && ReferenceEquals(target, _player.Creature))
        {
            HornetPlasmiumRules.ClearLastHitAbsorbed(target);
        }

        return amount;
    }

    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (!CombatManager.Instance.IsInProgress
            || _player?.Creature == null
            || target != _player.Creature
            || amount <= 0m)
        {
            return amount;
        }

        if (HornetCombatRules.IsEnemyAttackDamage(dealer, props)
            && HornetCombatRules.GetEnemyUnblockedHitCount(_player, dealer) >= HornetCombatRules.MaxEnemyUnblockedHitsPerMove)
        {
            return 0m;
        }

        return Math.Min(amount, HornetCombatRules.MaxUnblockedHpLossPerHit);
    }

    public override Task BeforeAttack(AttackCommand command)
    {
        if (_player?.Creature == null
            || command == null
            || command.Attacker == null
            || command.Attacker.Side == _player.Creature.Side)
        {
            return Task.CompletedTask;
        }

        bool targetsOwner = ReferenceEquals(command.SingleTarget, _player.Creature)
                            || command.TargetSide == _player.Creature.Side
                            || (command.IsRandomlyTargeted
                                && command.Attacker.Side != _player.Creature.Side);
        if (!targetsOwner)
        {
            return Task.CompletedTask;
        }

        _inIncomingEnemyAttack = true;
        _pendingHurtPresentation = false;
        return Task.CompletedTask;
    }

    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (!_inIncomingEnemyAttack
            || _player?.Creature == null
            || command?.Attacker == null
            || command.Attacker.Side == _player.Creature.Side)
        {
            return Task.CompletedTask;
        }

        _inIncomingEnemyAttack = false;
        if (!_pendingHurtPresentation)
        {
            return Task.CompletedTask;
        }

        _pendingHurtPresentation = false;
        Creature? ownerCreature = _player.Creature;
        if (ownerCreature != null
            && !ownerCreature.IsDead
            && !CombatManager.Instance.IsOverOrEnding)
        {
            PlayHornetHurtPresentation(ownerCreature);
        }

        return Task.CompletedTask;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_player?.Creature == null
            || target != _player.Creature
            || result == null
            || !HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor(target, result))
        {
            return;
        }

        if (_inIncomingEnemyAttack && HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            _pendingHurtPresentation = true;
        }
        else if (!target.IsDead && !CombatManager.Instance.IsOverOrEnding)
        {
            PlayHornetHurtPresentation(target);
        }

        if (HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            HornetCombatRules.RecordEnemyUnblockedHit(_player, dealer);
        }

        await HornetHunterFocusRules.HalveFocusAsync(_player, cardSource);
    }

    private void PlayHornetHurtPresentation(Creature target)
    {
        if (target == null || target.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        bool allowAudio = _lastHurtPresentationAudioTicksMs == 0
                          || now - _lastHurtPresentationAudioTicksMs >= HurtPresentationAudioThrottleMs;
        if (allowAudio)
        {
            _lastHurtPresentationAudioTicksMs = now;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            target,
            HornetCreatureVisuals.HurtAnimName,
            vfxName: null,
            sfxPath: allowAudio ? SilksongAssetPaths.HornetHurtSfx : null,
            fps: HornetCreatureVisuals.HurtAnimFps,
            loop: false,
            sfxGainOffsetDb: HurtPhysicalSfxGainOffsetDb);

        if (!allowAudio)
        {
            return;
        }

        string voicePath = NextHurtVoiceSfxPath();
        if (!string.IsNullOrEmpty(voicePath))
        {
            HornetCombatAudio.PlaySfxIfExists(voicePath, HurtVoiceSfxGainOffsetDb);
        }
    }

    private string NextHurtVoiceSfxPath()
    {
        string[] paths = SilksongAssetPaths.HornetHurtVoiceSfxPaths;
        if (paths.Length == 0)
        {
            return string.Empty;
        }

        int index = _nextHurtVoiceIndex % paths.Length;
        if (index < 0)
        {
            index = 0;
        }

        _nextHurtVoiceIndex = (index + 1) % paths.Length;
        return paths[index];
    }

    // ===== 齿轮蜂协同追击（攻击牌命中）=====

    public override Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (_player?.Creature == null
            || dealer != _player.Creature
            || target == null
            || result == null
            || cardSource == null
            || cardSource.Type != CardType.Attack)
        {
            return Task.CompletedTask;
        }

        return HornetCogflyManager.HandleAttackCardHitAsync(
            choiceContext,
            dealer,
            target,
            result,
            cardSource);
    }

    // ===== 金币加成（建筑师，战斗内外均生效）=====

    public override decimal ModifyGoldGained(Player player, decimal amount)
    {
        if (_player == null
            || player != _player
            || ActiveCrest is not HornetArchitectCrest)
        {
            return amount;
        }

        return amount * GoldGainMultiplier;
    }

    // ===== RitsuLib 副资源：灵丝上限（寄生诅咒 / 丝轴碎片 / 收割者无限）与灵魂挥霍 =====

    public decimal ModifyMaxSecondaryResource(SecondaryResourceMaxContext context, decimal amount)
    {
        if (_player == null
            || context.Player != _player
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal))
        {
            return amount;
        }

        if (HornetParasiteCurse.IsInHand(_player))
        {
            return Math.Min(amount, HornetParasiteCurse.SilkMaxWhileInHand);
        }

        if (SilksongModSettings.HighCeilingMode && ActiveCrest is HornetReaperCrest)
        {
            return Math.Max(amount, (decimal)SilkResource.MaxHardSilk);
        }

        amount += HornetSpoolFragmentRelic.GetBonusMaxSilk(_player);
        return amount;
    }

    public async Task AfterSecondaryResourceSpent(SecondaryResourceSpendContext context)
    {
        if (_player == null
            || !SilksongModSettings.HighCeilingMode
            || context.Player != _player
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal)
            || context.Amount <= 0
            || ActiveCrest is not HornetReaperCrest)
        {
            return;
        }

        await HornetSoulSpendPower.AddSpentSilkAsync(_player, context.Amount);
    }
}
