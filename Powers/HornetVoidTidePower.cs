using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【虚空浪潮】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 内部 Data 保存施放瞬间的手牌快照（<see cref="Data.Snapshot"/>）与本回合每次触须抽击伤害；
/// - 对快照中的卡牌：能量消耗动态归 0、临时附加【消耗】关键词，并在出牌结果位置钩子中强制送入消耗堆；
///   同时 <see cref="HornetRedToolCard"/> 与 <see cref="HornetPinBadgePower"/> 的自动回手会先检查本 Power
///   并让位，确保 0 费强制消耗优先于丝弹 / 针徽回手；
/// - 每当你打出任意一张牌（不含【虚空浪潮】自身），用确定性 <c>RunState.Rng.CombatTargets</c> 随机选取 1 名存活敌人，
///   造成无视力量的伤害，并在目标敌人身上播放漆黑尖刺虚空触须抽击（绝不放失心蕾丝人物本体）+ 暗紫闪光 + 音效；
/// - 本回合结束时清空快照、剥离临时费用/消耗修饰并移除本 Power，绝不永久污染手牌。
/// </summary>
public sealed class HornetVoidTidePower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>施放瞬间锁定的手牌快照（仅本场战斗存活实例）。</summary>
        public readonly HashSet<CardModel> Snapshot = new();

        /// <summary>每次触须抽击的伤害（多次施放叠加）。</summary>
        public decimal Damage;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetVoidTidePowerIcon(),
            SilksongAssetPaths.VanillaHornetVoidTidePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetVoidTidePowerIcon(),
            SilksongAssetPaths.VanillaHornetVoidTidePowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>战斗内动态描述（显示触须伤害）；规范模板预览使用 .preview 通用文案避免 0 点伤害。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Damage", (int)GetInternalData<Data>().Damage);
            return description;
        }
    }

    /// <summary>施加/叠加【虚空浪潮】：并入快照集合并累加触须伤害，随后刷新本地手牌角标。</summary>
    public static async Task ApplyVoidTideAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        IReadOnlyList<CardModel>? snapshot,
        decimal damagePerTrigger,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || target.Player == null)
        {
            return;
        }

        HornetVoidTidePower? power = await PowerCmd.Apply<HornetVoidTidePower>(
            choiceContext,
            target,
            1m,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        if (snapshot != null)
        {
            for (int i = 0; i < snapshot.Count; i++)
            {
                CardModel? card = snapshot[i];
                if (card != null
                    && card.IsMutable
                    && ReferenceEquals(card.Owner, target.Player)
                    && !(card is HornetVoidTide)
                    && card is not HornetCrestBindCard
                    && !card.EnergyCost.CostsX)
                {
                    data.Snapshot.Add(card);
                }
            }
        }

        data.Damage += System.Math.Max(0m, damagePerTrigger);
        power.Flash();
        SilkResource.RefreshHandCardPreviews(target.Player);
    }

    /// <summary>该牌当前是否处于【虚空浪潮】快照中（供丝弹 / 针徽回手钩子让位强制消耗）。</summary>
    public static bool ShouldForceExhaust(Creature? owner, CardModel? card)
    {
        return owner != null
               && card != null
               && owner.GetPower<HornetVoidTidePower>() is { } power
               && power.ContainsSnapshotCard(card);
    }

    private bool ContainsSnapshotCard(CardModel? card)
    {
        if (card == null || base.Owner == null)
        {
            return false;
        }

        Player? player = base.Owner.Player;
        return player != null
               && ReferenceEquals(card.Owner, player)
               && GetInternalData<Data>().Snapshot.Contains(card);
    }

    /// <summary>快照内卡牌能量消耗动态归 0。</summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!ContainsSnapshotCard(card))
        {
            return false;
        }

        modifiedCost = 0m;
        return originalCost != 0m;
    }

    /// <summary>快照内卡牌临时附加【消耗】关键词（随 Power 移除自动失效，不写入卡牌永久关键词）。</summary>
    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (!ContainsSnapshotCard(card))
        {
            return false;
        }

        return keywords.Add(CardKeyword.Exhaust);
    }

    /// <summary>快照内卡牌打出结果强制送入消耗堆，优先于任何自动回手逻辑。</summary>
    public override CardLocation ModifyCardPlayResultLocation(
        CardModel card,
        bool isAutoPlay,
        ResourceInfo resources,
        CardLocation location)
    {
        if (!ContainsSnapshotCard(card) || base.Owner?.Player == null)
        {
            return location;
        }

        if (!ReferenceEquals(location.player, base.Owner.Player))
        {
            return location;
        }

        if (location.pileType is PileType.Exhaust)
        {
            return location;
        }

        location.pileType = PileType.Exhaust;
        location.position = CardPilePosition.Bottom;
        return location;
    }

    /// <summary>每打出 1 张牌（不含虚空浪潮自身）随机对 1 名存活敌人触发一次虚空触须抽击。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || cardPlay?.Card == null
            || cardPlay.Card is HornetVoidTide
            || cardPlay.Player == null
            || !ReferenceEquals(cardPlay.Player, owner.Player))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.Damage <= 0m)
        {
            return;
        }

        Player? player = owner.Player;
        ICombatState? combatState = owner.CombatState;
        if (player == null || combatState == null)
        {
            return;
        }

        List<Creature> enemies = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable != null)
        {
            for (int i = 0; i < hittable.Count; i++)
            {
                Creature? enemy = hittable[i];
                if (enemy != null && !enemy.IsDead && enemy.Side != owner.Side)
                {
                    enemies.Add(enemy);
                }
            }
        }

        if (enemies.Count == 0)
        {
            return;
        }

        Creature? target = player.RunState.Rng.CombatTargets.NextItem(enemies);
        if (target == null || target.IsDead)
        {
            return;
        }

        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);
        if (targetCenter.HasValue)
        {
            HornetCombatVfx.PlayLostLaceTendrilStrike(targetCenter.Value);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.LostLaceTentaclesSfx);
        await CreatureCmd.Damage(
            choiceContext,
            target,
            data.Damage,
            ValueProp.Unpowered,
            owner,
            null,
            null);
    }

    /// <summary>我方回合结束：清空快照、恢复手牌费用与消耗属性并移除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        ClearSnapshotAndRefresh();
        if (Amount > 0)
        {
            await PowerCmd.Remove(this);
        }
    }

    /// <summary>Power 被移除（回合结束 / 战斗结束 / 净化）时兜底清理快照并刷新手牌。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        ClearSnapshotAndRefresh();
        return Task.CompletedTask;
    }

    private void ClearSnapshotAndRefresh()
    {
        if (!base.IsMutable)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.Snapshot.Count == 0)
        {
            return;
        }

        data.Snapshot.Clear();
        Player? player = base.Owner?.Player;
        if (player != null)
        {
            SilkResource.RefreshHandCardPreviews(player);
        }
    }
}
