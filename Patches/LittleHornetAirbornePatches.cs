using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【空中优先抽【限空】】：
/// 补丁原版抽牌底层入口 <c>CardPileCmd.DrawInternal(PlayerChoiceContext, decimal, Player, bool)</c>（异步方法）。
/// 仅当抽牌的玩家是大黄蜂、处于空中状态、且抽牌堆或弃牌堆（可能被洗入抽牌堆）中存在带【限空】关键词的牌时接管：
/// - 每次抽牌前若抽牌堆非空，优先选择抽牌堆中从上到下第一张带【限空】的牌（确定性顺序，不引入额外随机）；
/// - 抽牌堆为空时的洗牌仍走原版 <see cref="CardPileCmd.ShuffleIfNecessary"/>；洗牌后同样优先选取【限空】牌；
/// - 其余逻辑（Hook.ShouldDraw / AfterPreventingDraw / 动态手牌上限 / History.CardDrawn / Hook.AfterCardDrawn /
///   InvokeDrawn / 抽牌音效 / 无法抽牌提示）与原版保持一致；非上述情况直接放行原版实现。
/// </summary>
public sealed class LittleHornetAirborneDrawPriorityPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_airborne_draw_priority";

    public static bool IsCritical => false;

    public static string Description =>
        "Prioritize drawing cards with the Airborne Only keyword for airborne Hornet players in CardPileCmd.DrawInternal";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardPileCmd),
                "DrawInternal",
                [typeof(PlayerChoiceContext), typeof(decimal), typeof(Player), typeof(bool)])
        ];
    }

    public static bool Prefix(
        PlayerChoiceContext choiceContext,
        decimal count,
        Player player,
        bool fromHandDraw,
        ref Task<IEnumerable<CardModel>> __result)
    {
        if (player == null || !LittleHornetRules.IsLittleHornetPlayer(player) || !LittleHornetRules.IsAirborne(player))
        {
            return true;
        }

        if (!HasAirborneOnlyInDrawOrDiscard(player))
        {
            return true;
        }

        __result = DrawInternalWithAirbornePriority(choiceContext, count, player, fromHandDraw);
        return false;
    }

    private static bool HasAirborneOnlyInDrawOrDiscard(Player player)
    {
        return PileType.Draw.GetPile(player).Cards.Any(SilkKeywords.HasAirborneOnly)
               || PileType.Discard.GetPile(player).Cards.Any(SilkKeywords.HasAirborneOnly);
    }

    /// <summary>与原版 CardPileCmd.CheckIfDrawIsPossibleAndShowThoughtBubbleIfNot 行为一致（手牌上限取动态值）。</summary>
    private static bool CanDrawNow(Player player)
    {
        if (PileType.Draw.GetPile(player).Cards.Count + PileType.Discard.GetPile(player).Cards.Count == 0)
        {
            ThinkCmd.Play(new LocString("combat_messages", "NO_DRAW"), player.Creature, 2.0);
            return false;
        }

        if (PileType.Hand.GetPile(player).Cards.Count >= LittleHornetRules.GetMaxHandSize(player))
        {
            ThinkCmd.Play(new LocString("combat_messages", "HAND_FULL"), player.Creature, 2.0);
            return false;
        }

        return true;
    }

    private static async Task<IEnumerable<CardModel>> DrawInternalWithAirbornePriority(
        PlayerChoiceContext choiceContext,
        decimal count,
        Player player,
        bool fromHandDraw)
    {
        if (CombatManager.Instance.IsOverOrEnding)
        {
            return Array.Empty<CardModel>();
        }

        ICombatState? combatState = player.Creature.CombatState;
        if (combatState == null)
        {
            return Array.Empty<CardModel>();
        }

        if (!Hook.ShouldDraw(combatState, player, fromHandDraw, out AbstractModel? modifier))
        {
            if (modifier != null)
            {
                await Hook.AfterPreventingDraw(combatState, modifier);
            }

            return Array.Empty<CardModel>();
        }

        List<CardModel> result = [];
        CardPile hand = PileType.Hand.GetPile(player);
        CardPile drawPile = PileType.Draw.GetPile(player);
        int drawsRequested = count > 0m ? (int)Math.Ceiling(count) : 0;
        if (drawsRequested == 0)
        {
            return result;
        }

        int maxHand = LittleHornetRules.GetMaxHandSize(player);
        int freeSlots = Math.Max(0, maxHand - hand.Cards.Count);
        if (freeSlots == 0)
        {
            CanDrawNow(player);
            return result;
        }

        for (int i = 0; i < drawsRequested; i++)
        {
            if (freeSlots <= 0)
            {
                break;
            }

            if (CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            if (!CanDrawNow(player))
            {
                break;
            }

            await CardPileCmd.ShuffleIfNecessary(choiceContext, player);
            if (!CanDrawNow(player))
            {
                break;
            }

            CardModel? card = drawPile.Cards.FirstOrDefault(SilkKeywords.HasAirborneOnly)
                              ?? drawPile.Cards.FirstOrDefault();
            if (card == null || hand.Cards.Count >= LittleHornetRules.GetMaxHandSize(player))
            {
                break;
            }

            result.Add(card);
            await CardPileCmd.Add(card, hand);
            CombatManager.Instance.History.CardDrawn(combatState, card, fromHandDraw);
            await Hook.AfterCardDrawn(combatState, choiceContext, card, fromHandDraw);
            card.InvokeDrawn();
            NDebugAudioManager.Instance?.Play("card_deal.mp3", 0.25f, PitchVariance.Small);

            maxHand = LittleHornetRules.GetMaxHandSize(player);
            freeSlots = Math.Max(0, maxHand - hand.Cards.Count);
        }

        return result;
    }
}

/// <summary>
/// 【空中免疫荆棘反伤】：
/// 补丁原版荆棘 <see cref="ThornsPower.BeforeDamageReceived"/>（ThornsPower 为所有荆棘效果的统一实现，
/// TemporaryThornsPower / ChoBarbsPower 等最终也会应用 ThornsPower）。
/// 若触发反伤的伤害来源（dealer）是大黄蜂且处于空中状态，则跳过本次荆棘反伤。
/// </summary>
public sealed class LittleHornetThornsImmunityPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_airborne_thorns_immunity";

    public static bool IsCritical => false;

    public static string Description =>
        "Prevent ThornsPower retaliation against airborne Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(ThornsPower), nameof(ThornsPower.BeforeDamageReceived))
        ];
    }

    public static bool Prefix(Creature? dealer, ref Task __result)
    {
        if (dealer == null)
        {
            return true;
        }

        if (LittleHornetRules.IsLittleHornetCreature(dealer) && LittleHornetRules.IsAirborne(dealer))
        {
            __result = Task.CompletedTask;
            return false;
        }

        return true;
    }
}

/// <summary>
/// 【空中免疫攻击反伤 · 火焰屏障】：
/// 补丁原版 <see cref="FlameBarrierPower.AfterDamageReceived"/>：该 Power 在受到攻击伤害后对攻击者（dealer）造成反伤。
/// 若攻击者为处于空中状态的大黄蜂，则跳过本次反伤。非空中大黄蜂/其他角色/联机队友不受影响。
/// </summary>
public sealed class LittleHornetFlameBarrierImmunityPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_airborne_flame_barrier_immunity";

    public static bool IsCritical => false;

    public static string Description =>
        "Prevent FlameBarrierPower retaliation against airborne Hornet attackers";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(FlameBarrierPower), nameof(FlameBarrierPower.AfterDamageReceived))
        ];
    }

    public static bool Prefix(ValueProp props, Creature? dealer, ref Task __result)
    {
        if (!LittleHornetRetaliationImmunity.ShouldSkip(props, dealer))
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// 【空中免疫攻击反伤 · 反射】：
/// 补丁原版 <see cref="ReflectPower.AfterDamageReceived"/>：该 Power 将受到的格挡伤害反弹给攻击者（dealer）。
/// 若攻击者为处于空中状态的大黄蜂，则跳过本次反弹伤害。
/// </summary>
public sealed class LittleHornetReflectImmunityPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_airborne_reflect_immunity";

    public static bool IsCritical => false;

    public static string Description =>
        "Prevent ReflectPower retaliation against airborne Hornet attackers";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(ReflectPower), nameof(ReflectPower.AfterDamageReceived))
        ];
    }

    public static bool Prefix(ValueProp props, Creature? dealer, ref Task __result)
    {
        if (!LittleHornetRetaliationImmunity.ShouldSkip(props, dealer))
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// 攻击反伤免疫统一判定：攻击者为处于空中状态的大黄蜂且本次为攻击伤害时，免疫所有受击反伤类效果。
/// </summary>
internal static class LittleHornetRetaliationImmunity
{
    public static bool ShouldSkip(ValueProp props, Creature? dealer)
    {
        return dealer != null
               && props.IsPoweredAttack()
               && LittleHornetRules.IsLittleHornetCreature(dealer)
               && LittleHornetRules.IsAirborne(dealer);
    }
}
