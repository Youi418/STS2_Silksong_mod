using System;
using MegaCrit.Sts2.Core.Logging;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Utils.Persistence;

namespace SilksongMod;

/// <summary>
/// RitsuLib 持久化设置模型：存放在模组全局数据存储中的 JSON 模型（默认值由属性初始化器提供）。
/// </summary>
public sealed class SilksongModSettingsModel
{
    /// <summary>联机精简模式（默认关闭）：开局附赠蜕形纹章 + 自由任选任意数量事件纹章（想拿几个拿几个），并关闭大黄蜂全部专属事件与首战畸芽。</summary>
    public bool CoopLiteMode { get; set; }
}

/// <summary>
/// 大黄蜂模组 RitsuLib 设置面板入口：
/// - 使用 RitsuLib 标准 <see cref="ModDataStore"/> 全局数据存储与 <see cref="RitsuLibFramework.RegisterModSettings"/> 注册；
/// - 仅提供一个默认关闭的布尔开关「联机精简模式（跳过专属事件）」；
/// - 页面/开关/描述中英双语文案使用本地化表 <c>relics</c> 中的独立键，缺失时回退到内置中英文本。
/// </summary>
public static class SilksongModSettings
{
    public const string ModId = SilksongModInitializer.ModId;
    public const string DataKey = "silksong_mod_settings";
    public const string FileName = "silksong_mod_settings.json";

    private static bool _registered;

    /// <summary>
    /// 联机精简模式开关（默认 false）：读取 RitsuLib 持久化设置模型；未注册/读取失败时安全回退 false。
    /// </summary>
    public static bool CoopLiteMode
    {
        get
        {
            if (!_registered)
            {
                return false;
            }

            try
            {
                return ModDataStore.For(ModId).Get<SilksongModSettingsModel>(DataKey).CoopLiteMode;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 在模组初始化时调用：注册全局设置数据槽与 RitsuLib 设置页（幂等）。
    /// </summary>
    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        try
        {
            ModDataStore.For(ModId).Register<SilksongModSettingsModel>(
                DataKey,
                FileName,
                SaveScope.Global,
                () => new SilksongModSettingsModel(),
                autoCreateIfMissing: true);

            RitsuLibFramework.RegisterModSettings(ModId, page =>
            {
                ModSettingsText pageTitle = Text(
                    "SILKSONG_MOD_SETTINGS.title",
                    "空洞骑士：丝之歌 — 大黄蜂",
                    "Silksong: Hornet");
                page.WithTitle(pageTitle)
                    .WithModDisplayName(pageTitle)
                    .AddSection("coop_lite", section =>
                    {
                        section.AddToggle(
                            "coop_lite_mode",
                            Text(
                                "SILKSONG_MOD_SETTINGS.coop_lite.name",
                                "联机精简模式（跳过专属事件）",
                                "Co-op Lite Mode (Skip Hornet Events)"),
                            CreateCoopLiteBinding(),
                            Text(
                                "SILKSONG_MOD_SETTINGS.coop_lite.description",
                                "开启后：大黄蜂开局直接附赠【蜕形纹章】，并可自由任选任意数量的 6 枚事件纹章（收割者 / 漫游者 / 野兽 / 女巫 / 建筑师 / 萨满，想拿几个拿几个）；同时关闭大黄蜂全部专属地图事件与首战【畸芽】奖励，避免联机时占用队友问号房。注意：多人联机时请所有玩家保持此开关一致。",
                                "When enabled: Hornet starts with Vesticrest and can freely pick any number of the 6 Event Crests (Reaper / Wanderer / Beast / Witch / Architect / Shaman); all Hornet-exclusive map events and the first-combat Twisted Bud offer are disabled so co-op teammates are not pulled into Hornet events. Note: All players must keep this setting identical in multiplayer."),
                            null);
                    });
            });

            _registered = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 注册 RitsuLib 设置页失败（将保持默认关闭）：{ex}");
        }
    }

    private static ModSettingsValueBinding<SilksongModSettingsModel, bool> CreateCoopLiteBinding()
    {
        return new ModSettingsValueBinding<SilksongModSettingsModel, bool>(
            ModId,
            DataKey,
            SaveScope.Global,
            static model => model.CoopLiteMode,
            static (model, value) =>
            {
                model.CoopLiteMode = value;
                ModDataStore.For(ModId).Save(DataKey);
            });
    }

    /// <summary>
    /// 读取本地化表 <c>relics</c> 中的设置文本；正常运行时按当前语言解析，缺失/异常时回退默认中文文本。
    /// </summary>
    private static ModSettingsText Text(string key, string zhFallback, string enFallback)
    {
        return ModSettingsText.Dynamic(() =>
        {
            try
            {
                string? resolved = new MegaCrit.Sts2.Core.Localization.LocString("relics", key).GetFormattedText();
                if (string.IsNullOrEmpty(resolved) || string.Equals(resolved, key, StringComparison.Ordinal))
                {
                    return IsChineseLocale() ? zhFallback : enFallback;
                }

                return resolved;
            }
            catch (Exception)
            {
                return IsChineseLocale() ? zhFallback : enFallback;
            }
        });
    }

    private static bool IsChineseLocale()
    {
        try
        {
            string? language = MegaCrit.Sts2.Core.Localization.LocManager.Instance?.Language;
            return !string.IsNullOrEmpty(language)
                   && language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
