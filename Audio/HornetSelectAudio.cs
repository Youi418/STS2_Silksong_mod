using System;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Saves;
using SilksongMod.Assets;
using SilksongMod.Characters;

namespace SilksongMod.Audio;

/// <summary>
/// 大黄蜂选人界面双轨音频的静态入口：
/// 1. 选中音效轨：拦截大黄蜂的 CharacterSelectSfx 标记，用独立 AudioStreamPlayer 播放 hornet_select.ogg；
/// 2. 背景音乐轨：选中大黄蜂时临时静音原版 FMOD 菜单音乐总线，用独立 AudioStreamPlayer 循环播放 hornet_select_bgm.ogg。
/// 只对大黄蜂生效，离开选人界面/切换其他角色/开始对局时恢复原版音乐。
/// </summary>
internal static class HornetSelectAudio
{
    private const string HornetCharacterId = "hornet";
    private const string ControllerNodeName = "SilksongModHornetSelectAudio";

    private static HornetSelectAudioController? _controller;

    /// <summary>判断角色模型是否为大黄蜂（类型或 ModelId 双重匹配）。</summary>
    public static bool IsHornet(CharacterModel? character)
    {
        if (character == null)
        {
            return false;
        }

        return character is Hornet
               || string.Equals(character.Id.Entry, HornetCharacterId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>判断 SfxCmd.Play 请求的路径是否为大黄蜂选中音效内部标记。</summary>
    public static bool IsHornetSelectSfxMarker(string? sfxPath)
    {
        return string.Equals(sfxPath, SilksongAssetPaths.HornetSelectSfxSentinel, StringComparison.Ordinal);
    }

    /// <summary>选人界面选择角色（SelectCharacter）时调用。</summary>
    public static void OnCharacterSelected(CharacterModel? character, bool isRandom)
    {
        HornetSelectAudioController? controller = EnsureController();
        if (controller == null)
        {
            return;
        }

        if (!isRandom && IsHornet(character))
        {
            controller.BeginHornetSelection();
        }
        else
        {
            // 切到其他角色/随机按钮：淡出大黄蜂 BGM 并恢复原版菜单 BGM。
            controller.EndHornetSelection(fadeOut: true);
        }
    }

    /// <summary>拦截到大黄蜂选中音效标记时播放嘎拉玛音效。</summary>
    public static void PlaySelectSfx()
    {
        EnsureController()?.PlaySelectSfx();
    }

    /// <summary>关闭选人界面（返回主菜单等）时调用：立即停止并恢复原版音乐。</summary>
    public static void OnLeaveCharacterSelect()
    {
        _controller?.EndHornetSelection(fadeOut: false);
    }

    /// <summary>点击开始游戏/大厅真正开始对局（BeginRun）时调用：立即停止并恢复原版音乐总线。</summary>
    public static void OnRunStarting()
    {
        _controller?.EndHornetSelection(fadeOut: false);
    }

    private static HornetSelectAudioController? EnsureController()
    {
        try
        {
            if (_controller != null && GodotObject.IsInstanceValid(_controller) && _controller.IsInsideTree())
            {
                return _controller;
            }

            if (_controller != null && GodotObject.IsInstanceValid(_controller))
            {
                _controller.QueueFree();
            }

            _controller = null;

            Node? parent = NGame.Instance;
            if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
            {
                if (Engine.GetMainLoop() is not SceneTree tree || tree.Root == null)
                {
                    return null;
                }

                parent = tree.Root;
            }

            HornetSelectAudioController? existing = parent.GetNodeOrNull<HornetSelectAudioController>(ControllerNodeName);
            if (existing != null && GodotObject.IsInstanceValid(existing))
            {
                _controller = existing;
                return existing;
            }

            var controller = new HornetSelectAudioController
            {
                Name = ControllerNodeName
            };
            parent.AddChild(controller);
            _controller = controller;
            return controller;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 创建大黄蜂选人音频控制器失败: {ex.Message}");
            return null;
        }
    }
}

/// <summary>
/// 持久挂载在 NGame 下的 Godot 音频节点，持有 SFX / BGM 两个独立 AudioStreamPlayer，
/// 负责淡入淡出、循环兜底、音量设置同步以及原版 FMOD 音乐总线的静音/恢复。
/// </summary>
internal partial class HornetSelectAudioController : Node
{
    private const float FadeInSeconds = 0.6f;
    private const float FadeOutSeconds = 0.2f;
    private const float MinLinearGain = 0.0001f;
    private const float SilentDb = -80f;

    private AudioStreamPlayer? _sfxPlayer;
    private AudioStreamPlayer? _bgmPlayer;
    private AudioStream? _sfxStream;
    private AudioStream? _bgmStream;

    /// <summary>大黄蜂当前被选中，BGM 应保持播放（淡入中或已完全淡入）。</summary>
    private bool _bgmRequested;

    /// <summary>BGM 正在淡出，淡出结束后停止并恢复原版音乐。</summary>
    private bool _bgmStopping;

    /// <summary>BGM 当前淡入/淡出系数 0..1。</summary>
    private float _bgmFade;

    /// <summary>是否已把原版 FMOD 音乐总线临时静音，需要在离开时恢复。</summary>
    private bool _vanillaMusicMuted;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        EnsurePlayers();
        SetProcess(true);
    }

    public override void _ExitTree()
    {
        _bgmRequested = false;
        _bgmStopping = false;
        _bgmFade = 0f;
        try
        {
            _bgmPlayer?.Stop();
            _sfxPlayer?.Stop();
        }
        catch (Exception)
        {
            // 节点销毁阶段忽略异常。
        }

        RestoreVanillaMusic();
    }

    private void EnsurePlayers()
    {
        if (_sfxPlayer != null && GodotObject.IsInstanceValid(_sfxPlayer))
        {
            return;
        }

        _sfxPlayer = new AudioStreamPlayer
        {
            Name = "HornetSelectSfxPlayer",
            Bus = "Master",
            VolumeDb = SilentDb
        };
        AddChild(_sfxPlayer);

        _bgmPlayer = new AudioStreamPlayer
        {
            Name = "HornetSelectBgmPlayer",
            Bus = "Master",
            VolumeDb = SilentDb
        };
        AddChild(_bgmPlayer);
    }

    /// <summary>播放（或重播）嘎拉玛选中音效。</summary>
    public void PlaySelectSfx()
    {
        EnsurePlayers();
        if (_sfxPlayer == null)
        {
            return;
        }

        _sfxStream = LoadStream(SilksongAssetPaths.HornetSelectSfxAudio, _sfxStream, loop: false);
        if (_sfxStream == null)
        {
            return;
        }

        _sfxPlayer.Stop();
        _sfxPlayer.Stream = _sfxStream;
        UpdateVolumes();
        _sfxPlayer.Play();
        SetProcess(true);
    }

    /// <summary>选中大黄蜂：播放选中音效，并（仅首次）静音原版菜单 BGM 后淡入大黄蜂 BGM。</summary>
    public void BeginHornetSelection()
    {
        EnsurePlayers();
        PlaySelectSfx();

        if (_bgmPlayer == null || _bgmRequested)
        {
            return;
        }

        _bgmStream = LoadStream(SilksongAssetPaths.HornetSelectBgmAudio, _bgmStream, loop: true);
        if (_bgmStream == null)
        {
            // 缺 BGM 资源时不要静音原版音乐，避免选人界面无声。
            return;
        }

        _bgmRequested = true;
        _bgmStopping = false;
        MuteVanillaMusic();

        if (_bgmPlayer.Playing && _bgmPlayer.Stream == _bgmStream)
        {
            // 从淡出中切回大黄蜂：保持当前进度继续淡入，不重启音乐。
            SetProcess(true);
            return;
        }

        _bgmFade = 0f;
        _bgmPlayer.Stream = _bgmStream;
        _bgmPlayer.VolumeDb = SilentDb;
        _bgmPlayer.Play();
        SetProcess(true);
    }

    /// <summary>
    /// 离开大黄蜂选择：
    /// fadeOut=true（切换其他角色）时短暂淡出后恢复原版 BGM；
    /// fadeOut=false（返回主菜单/开始对局）时立即停止并恢复原版 BGM。
    /// </summary>
    public void EndHornetSelection(bool fadeOut)
    {
        EnsurePlayers();
        _bgmRequested = false;

        bool bgmPlaying = _bgmPlayer != null && _bgmPlayer.Playing;
        if (!bgmPlaying)
        {
            StopBgmImmediatelyInternal();
            if (!fadeOut)
            {
                _sfxPlayer?.Stop();
            }

            return;
        }

        if (fadeOut)
        {
            _bgmStopping = true;
            SetProcess(true);
            return;
        }

        StopBgmImmediatelyInternal();
        _sfxPlayer?.Stop();
    }

    private void StopBgmImmediatelyInternal()
    {
        _bgmRequested = false;
        _bgmStopping = false;
        _bgmFade = 0f;
        try
        {
            _bgmPlayer?.Stop();
        }
        catch (Exception)
        {
            // 忽略节点释放过程中的异常。
        }

        RestoreVanillaMusic();
    }

    public override void _Process(double delta)
    {
        EnsurePlayers();

        if (_bgmRequested)
        {
            _bgmFade = Mathf.Min(1f, _bgmFade + (float)delta / FadeInSeconds);
            if (_bgmPlayer != null && !_bgmPlayer.Playing && _bgmStream != null)
            {
                // 循环兜底：即便导入资源 Loop 标志未生效导致自然播完，也重新开始播放。
                _bgmPlayer.Stream = _bgmStream;
                _bgmPlayer.Play();
            }
        }
        else if (_bgmStopping)
        {
            _bgmFade = Mathf.Max(0f, _bgmFade - (float)delta / FadeOutSeconds);
            if (_bgmFade <= 0f)
            {
                StopBgmImmediatelyInternal();
            }
        }

        UpdateVolumes();

        bool stillActive = _bgmRequested
                           || _bgmStopping
                           || (_bgmPlayer != null && _bgmPlayer.Playing)
                           || (_sfxPlayer != null && _sfxPlayer.Playing);
        SetProcess(stillActive);
    }

    /// <summary>
    /// 同步游戏设置中的主音量 / SFX 音量 / BGM 音量。
    /// 原版 NAudioManager 把滑条值平方后写入 FMOD 总线（master^2 * channel^2），这里保持相同增益曲线。
    /// </summary>
    private void UpdateVolumes()
    {
        float master = ReadSetting(static s => s.VolumeMaster);
        float sfx = ReadSetting(static s => s.VolumeSfx);
        float bgm = ReadSetting(static s => s.VolumeBgm);

        double masterGain = (double)master * master;

        if (_sfxPlayer != null)
        {
            float sfxGain = (float)(masterGain * sfx * sfx);
            _sfxPlayer.VolumeDb = ToDb(sfxGain);
        }

        if (_bgmPlayer != null)
        {
            float bgmGain = (float)(masterGain * bgm * bgm) * _bgmFade;
            _bgmPlayer.VolumeDb = ToDb(bgmGain);
        }
    }

    private static float ReadSetting(Func<SettingsSave, float> selector)
    {
        try
        {
            SettingsSave? settings = SaveManager.Instance?.SettingsSave;
            if (settings != null)
            {
                return Mathf.Clamp(selector(settings), 0f, 1f);
            }
        }
        catch (Exception)
        {
            // 忽略存档尚未初始化等异常，使用默认值。
        }

        return 0.5f;
    }

    private static float ToDb(float linearGain)
    {
        return linearGain <= MinLinearGain ? SilentDb : Mathf.LinearToDb(linearGain);
    }

    private void MuteVanillaMusic()
    {
        if (_vanillaMusicMuted)
        {
            return;
        }

        try
        {
            NAudioManager? audio = NAudioManager.Instance;
            if (audio != null)
            {
                // 仅静音 FMOD 的 music 总线，让原版菜单 BGM 保持播放进度，切回时可无缝恢复。
                audio.SetBgmVol(0f);
                _vanillaMusicMuted = true;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 静音原版菜单 BGM 失败: {ex.Message}");
        }
    }

    private void RestoreVanillaMusic()
    {
        if (!_vanillaMusicMuted)
        {
            return;
        }

        _vanillaMusicMuted = false;
        try
        {
            float bgm = ReadSetting(static s => s.VolumeBgm);
            NAudioManager.Instance?.SetBgmVol(bgm);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 恢复原版菜单 BGM 失败: {ex.Message}");
        }
    }

    private static AudioStream? LoadStream(string path, AudioStream? cached, bool loop)
    {
        if (cached != null && GodotObject.IsInstanceValid(cached))
        {
            return cached;
        }

        if (!ResourceLoader.Exists(path))
        {
            Log.Warn($"[SilksongMod] 未找到音频资源: {path}");
            return null;
        }

        try
        {
            AudioStream? stream = ResourceLoader.Load<AudioStream>(path, null, ResourceLoader.CacheMode.Ignore);
            if (stream == null)
            {
                return null;
            }

            switch (stream)
            {
                case AudioStreamOggVorbis ogg:
                    ogg.Loop = loop;
                    break;
                case AudioStreamMP3 mp3:
                    mp3.Loop = loop;
                    break;
            }

            return stream;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 加载音频资源失败 {path}: {ex.Message}");
            return null;
        }
    }
}
