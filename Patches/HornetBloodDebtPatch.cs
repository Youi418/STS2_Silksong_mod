using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【野兽纹章 · 血债血偿】可打出高亮校验补丁：
/// 在 <see cref="PlayerCombatState.HasEnoughResourcesFor"/> 的 Postfix 中，若唯一阻止打出的原因是能量不足，
/// 且满足野兽缚丝血债血偿条件（非 X 费、无星费、无灵丝/弹药等其他拦截、生命足以支付），
/// 则清除 <see cref="UnplayableReason.EnergyCostTooHigh"/> 并返回可打出。
/// RitsuLib 的灵丝费用校验与其他引擎校验仍在 <c>CardModel.CanPlay</c> 中继续拦截，不受本补丁绕过。
/// </summary>
public sealed class HornetBloodDebtCanPlayPatch : IPatchMethod
{
    public static string PatchId => "hornet_blood_debt_can_play";

    public static bool IsCritical => false;

    public static string Description =>
        "Allow cards to highlight as playable when Beast Bind blood debt can cover the missing energy";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(PlayerCombatState),
                nameof(PlayerCombatState.HasEnoughResourcesFor),
                [typeof(CardModel), typeof(UnplayableReason).MakeByRefType()])
        ];
    }

    public static void Postfix(
        PlayerCombatState __instance,
        CardModel card,
        ref UnplayableReason reason,
        ref bool __result)
    {
        if (__result
            || card?.Owner == null
            || !ReferenceEquals(card.Owner.PlayerCombatState, __instance))
        {
            return;
        }

        if ((reason & ~UnplayableReason.EnergyCostTooHigh) != UnplayableReason.None)
        {
            return;
        }

        if (!HornetBloodDebtRules.TryComputeMissingEnergy(card.Owner, card, out _))
        {
            return;
        }

        reason &= ~UnplayableReason.EnergyCostTooHigh;
        __result = true;
    }
}

/// <summary>
/// 【野兽纹章 · 血债血偿】资源支付补丁：
/// 在实际打出的 <c>CardModel.SpendResources</c> 之前拦截，先消耗全部剩余能量，
/// 再按缺少能量 × 3 穿盾扣除生命值，返回与真实支付一致的资源信息。
/// </summary>
public sealed class HornetBloodDebtSpendPatch : IPatchMethod
{
    public static string PatchId => "hornet_blood_debt_spend";

    public static bool IsCritical => false;

    public static string Description =>
        "Pay missing energy with HP when a card is played under Beast Bind blood debt";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), nameof(CardModel.SpendResources))
        ];
    }

    public static bool Prefix(CardModel __instance, ref Task<(int, int)> __result)
    {
        if (__instance?.Owner == null
            || !HornetBloodDebtRules.TryComputeMissingEnergy(__instance.Owner, __instance, out _))
        {
            return true;
        }

        __result = HornetBloodDebtRules.SpendResourcesAsync(__instance);
        return false;
    }
}
