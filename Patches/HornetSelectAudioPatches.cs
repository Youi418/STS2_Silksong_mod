using System;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using SilksongMod.Audio;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 选人界面选中角色回调（NCharacterSelectScreen.SelectCharacter）：
/// 选中大黄蜂时启动双轨音频；切到其他角色或随机按钮时淡出大黄蜂 BGM 并恢复原版菜单音乐。
/// </summary>
public sealed class HornetCharacterSelectAudioPatch : IPatchMethod
{
    public static string PatchId => "hornet_character_select_audio_selection";

    public static bool IsCritical => false;

    public static string Description => "Play/stop Hornet-only character select SFX and BGM when selecting characters";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCharacterSelectScreen), "SelectCharacter", [typeof(NCharacterSelectButton)])
        ];
    }

    public static void Prefix(NCharacterSelectButton __0)
    {
        if (__0 == null)
        {
            return;
        }

        try
        {
            CharacterModel? character = __0.Character;
            HornetSelectAudio.OnCharacterSelected(character, __0.IsRandom);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 处理选人界面角色切换音频失败: {ex.Message}");
        }
    }
}

/// <summary>
/// 选人界面关闭（返回主菜单/被弹出）时立即停止大黄蜂 BGM 并恢复原版菜单 BGM。
/// </summary>
public sealed class HornetCharacterSelectClosedPatch : IPatchMethod
{
    public static string PatchId => "hornet_character_select_audio_closed";

    public static bool IsCritical => false;

    public static string Description => "Stop Hornet select BGM and restore vanilla music when character select closes";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCharacterSelectScreen), "OnSubmenuClosed")
        ];
    }

    public static void Postfix()
    {
        try
        {
            HornetSelectAudio.OnLeaveCharacterSelect();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 关闭选人界面清理音频失败: {ex.Message}");
        }
    }
}

/// <summary>
/// 开始对局（NCharacterSelectScreen.BeginRun）时立即停止大黄蜂 BGM 并恢复原版音乐总线音量，
/// 避免大黄蜂选人 BGM 串进第一层地牢或导致局内 FMOD 音乐被静音。
/// </summary>
public sealed class HornetCharacterSelectBeginRunPatch : IPatchMethod
{
    public static string PatchId => "hornet_character_select_audio_begin_run";

    public static bool IsCritical => false;

    public static string Description => "Stop Hornet select BGM and restore vanilla music bus before run starts";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCharacterSelectScreen), "BeginRun")
        ];
    }

    public static void Prefix()
    {
        try
        {
            HornetSelectAudio.OnRunStarting();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 开始对局时清理选人音频失败: {ex.Message}");
        }
    }
}

/// <summary>
/// 拦截大黄蜂专属 CharacterSelectSfx 内部标记，屏蔽借用的铁甲战士 FMOD 选中音效，
/// 改用独立 Godot AudioStreamPlayer 播放 hornet_select.ogg；其他角色音效不受影响。
/// </summary>
public sealed class HornetSelectSfxInterceptPatch : IPatchMethod
{
    public static string PatchId => "hornet_select_sfx_intercept";

    public static bool IsCritical => false;

    public static string Description => "Replace Hornet placeholder CharacterSelectSfx with custom Godot audio playback";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(SfxCmd), "Play", [typeof(string), typeof(float)])
        ];
    }

    public static bool Prefix(string __0)
    {
        if (!HornetSelectAudio.IsHornetSelectSfxMarker(__0))
        {
            return true;
        }

        try
        {
            HornetSelectAudio.PlaySelectSfx();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂选中音效失败: {ex.Message}");
        }

        // 跳过原版 FMOD 播放，避免借用铁甲战士音效。
        return false;
    }
}
