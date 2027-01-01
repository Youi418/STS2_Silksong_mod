using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>卡牌双模式描述切换：标准模式优先读取 <c>.description_standard</c>，高上限模式读取现行 <c>.description</c>。</summary>
public sealed class HornetCardDescriptionModePatch : IPatchMethod
{
    public static string PatchId => "hornet_card_description_mode";

    public static bool IsCritical => false;

    public static string Description => "Select standard/high-ceiling card description localization key dynamically";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_Description")
        ];
    }

    public static void Postfix(CardModel __instance, ref LocString __result)
    {
        if (HornetModeText.HighCeiling || !HornetModeText.UsesStandardCardDescription(__instance))
        {
            return;
        }

        var standard = new LocString("cards", __instance.Id.Entry + ".description_standard");
        if (standard.Exists())
        {
            __result = standard;
        }
    }
}

/// <summary>遗物双模式描述切换：标准模式优先读取 <c>.description_standard</c>，高上限模式读取现行 <c>.description</c>。</summary>
public sealed class HornetRelicDescriptionModePatch : IPatchMethod
{
    public static string PatchId => "hornet_relic_description_mode";

    public static bool IsCritical => false;

    public static string Description => "Select standard/high-ceiling relic description localization key dynamically";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicModel), "get_Description")
        ];
    }

    public static void Postfix(RelicModel __instance, ref LocString __result)
    {
        if (HornetModeText.HighCeiling || !HornetModeText.UsesStandardRelicDescription(__instance))
        {
            return;
        }

        var standard = new LocString("relics", __instance.Id.Entry + ".description_standard");
        if (standard.Exists())
        {
            __result = standard;
        }
    }
}

/// <summary>卡牌双模式关键词切换：保证中途切换设置后【强制真实伤害】与灵丝球【虚无】即时正确。</summary>
public sealed class HornetCardKeywordModePatch : IPatchMethod
{
    public static string PatchId => "hornet_card_keyword_mode";

    public static bool IsCritical => false;

    public static string Description => "Apply high-ceiling/standard keyword differences dynamically on CardModel.Keywords";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_Keywords")
        ];
    }

    public static void Postfix(CardModel __instance, ref IReadOnlySet<CardKeyword> __result)
    {
        IReadOnlySet<CardKeyword> current = __result;
        if (current == null || __instance == null)
        {
            return;
        }

        bool high = HornetModeText.HighCeiling;
        CardKeyword forced = SilkKeywords.ForcedTrueDamageKeyword;
        HashSet<CardKeyword>? copy = null;
        bool changed = false;

        void Ensure(bool present, CardKeyword keyword)
        {
            bool has = copy != null ? copy.Contains(keyword) : current.Contains(keyword);
            if (has == present)
            {
                return;
            }

            copy ??= new HashSet<CardKeyword>(current);
            if (present)
            {
                copy.Add(keyword);
            }
            else
            {
                copy.Remove(keyword);
            }

            changed = true;
        }

        if (HornetModeText.GainsForcedTrueKeywordInHighCeiling(__instance))
        {
            Ensure(high, forced);
        }
        else if (HornetModeText.HasForcedTrueKeywordInStandardMode(__instance))
        {
            Ensure(!high, forced);
        }

        if (__instance is HornetSilkOrb)
        {
            Ensure(!high, CardKeyword.Ethereal);
        }

        if (changed && copy != null)
        {
            __result = copy;
        }
    }
}