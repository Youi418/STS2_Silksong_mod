using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂专有机制静态悬停提示统一工厂与去重合并辅助。
/// 均通过 <c>static_hover_tips</c> 本地化表动态构造，避免缓存语言切换前的旧文本。
/// </summary>
public static class HornetHoverTips
{
    private const string LocTable = "static_hover_tips";

    /// <summary>【弹药】红色工具专属次数与装填规则。</summary>
    public static IHoverTip Ammo() => Create("SILKSONG_MOD_TIP_AMMO");

    /// <summary>【缚丝】灵丝消耗、回血/格挡与特殊增益。</summary>
    public static IHoverTip Bind() => Create("SILKSONG_MOD_TIP_BIND");

    /// <summary>【蓄力斩】各纹章专属重击牌与保留降费规则。</summary>
    public static IHoverTip ChargeSlash() => Create("SILKSONG_MOD_TIP_CHARGE_SLASH");

    /// <summary>【齿轮蜂】机械随从机制提示（按高上限模式切换标准/高上限描述）。</summary>
    public static IHoverTip Cogfly() => Create("SILKSONG_MOD_TIP_COGFLY", useStandardVariant: true);

    /// <summary>【丝之心】回合开始保底补丝机制提示。</summary>
    public static IHoverTip SilkHeart() => Create("SILKSONG_MOD_TIP_SILK_HEART");

    /// <summary>【灵火】机制提示（按高上限模式切换标准/高上限描述）。</summary>
    public static IHoverTip Wispfire() => Create("SILKSONG_MOD_TIP_WISPFIRE", useStandardVariant: true);

    private static IHoverTip Create(string key, bool useStandardVariant = false)
    {
        LocString title = new(LocTable, $"{key}.title");
        string descKey = $"{key}.description";
        if (useStandardVariant && !SilksongModSettings.HighCeilingMode)
        {
            LocString standard = new(LocTable, $"{key}.description_standard");
            if (standard.Exists())
            {
                descKey = $"{key}.description_standard";
            }
        }

        LocString description = new(LocTable, descKey);
        return new HoverTip(title, description);
    }

    /// <summary>合并多个悬停提示并按 Id 去重，避免同一卡牌出现重复悬停框。</summary>
    public static IEnumerable<IHoverTip> Combine(params IHoverTip?[] tips)
    {
        List<IHoverTip> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        if (tips != null)
        {
            foreach (IHoverTip? tip in tips)
            {
                AddTip(result, seen, tip);
            }
        }

        return result;
    }

    /// <summary>合并已有提示集合与附加提示，并按 Id 去重。</summary>
    public static IEnumerable<IHoverTip> Combine(IEnumerable<IHoverTip>? first, params IHoverTip?[] extras)
    {
        List<IHoverTip> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        AddGroup(result, seen, first);
        if (extras != null)
        {
            foreach (IHoverTip? tip in extras)
            {
                AddTip(result, seen, tip);
            }
        }

        return result;
    }

    /// <summary>合并两个提示集合与附加提示，并按 Id 去重。</summary>
    public static IEnumerable<IHoverTip> Combine(
        IEnumerable<IHoverTip>? first,
        IEnumerable<IHoverTip>? second,
        params IHoverTip?[] extras)
    {
        List<IHoverTip> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        AddGroup(result, seen, first);
        AddGroup(result, seen, second);
        if (extras != null)
        {
            foreach (IHoverTip? tip in extras)
            {
                AddTip(result, seen, tip);
            }
        }

        return result;
    }

    private static void AddGroup(List<IHoverTip> result, HashSet<string> seen, IEnumerable<IHoverTip>? group)
    {
        if (group == null)
        {
            return;
        }

        foreach (IHoverTip? tip in group)
        {
            AddTip(result, seen, tip);
        }
    }

    private static void AddTip(List<IHoverTip> result, HashSet<string> seen, IHoverTip? tip)
    {
        if (tip == null)
        {
            return;
        }

        string? id = tip.Id;
        if (!string.IsNullOrEmpty(id) && !seen.Add(id))
        {
            return;
        }

        result.Add(tip);
    }
}
