using System;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Saves;
using SilksongMod.Assets;
using SilksongMod.Mechanics;

namespace SilksongMod.Audio;

/// <summary>
/// 大黄蜂选人界面双轨音频的静态入口：
/// 1. 选中音效轨：拦截大黄蜂的 CharacterSelectSfx 标记，用独立 AudioStreamPlayer 播放 hornet_select.ogg；
/// 2. 背景音乐轨：选中大黄蜂时临时静音原版 FMOD 菜单音乐总线，用独立 AudioStreamPlayer 循环播放 hornet_select_bgm.ogg。
/// 只对大黄蜂生效，离开选人界面/切换其他角色/开始对局时恢复原版音乐。
/// </summary>
internal static class HornetSelectAudio
{
    private const string ControllerNodeName = "SilksongModHornetSelectAudio";

    private static HornetSelectAudioController? _controller;

    /// <summary>判断角色模型是否属于共享大黄蜂选人音频的角色（小黄蜂与新大黄蜂均生效）。</summary>
    public static bool IsHornet(CharacterModel? character)
    {
        return SilksongCharacterHelpers.UsesHornetVisualsAndAudio(character);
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

    /// <summary>
    /// 游戏默认滑条值（master / sfx / bgm 默认均为 0.5）。
    /// 为了让默认设置下输出基准 0 dB 左右响度，将 0.5 归一化为 1.0 倍增益，
    /// 不再沿用原版 FMOD 的 master² × channel² 双重平方衰减（默认仅 0.0625，约 -24 dB）。
    /// </summary>
    private const float DefaultSliderValue = 0.5f;

    /// <summary>音效基准增益（dB）。素材真峰值约 -0.9 dBFS，0 dB 基准可避免削波。</summary>
    private const float SfxGainDb = 0f;

    /// <summary>
    /// BGM 基准增益（dB）。素材本身较安静（综合响度约 -31.2 LUFS，真峰值约 -16.5 dBFS），
    /// 提升 +12 dB 后约 -19 LUFS，接近原版菜单音乐可听响度且仍有约 4.5 dB 峰值余量。
    /// </summary>
    private const float BgmGainDb = 12f;

    /// <summary>音效线性增益上限（约 0 dBFS，配合素材 -0.9 dBFS 峰值防止滑条拉满时削波）。</summary>
    private const float SfxMaxLinearGain = 1.0f;

    /// <summary>BGM 线性增益上限（+15.56 dB；+12 dB 基准下素材真峰值约 -0.9 dBFS，留出余量）。</summary>
    private const float BgmMaxLinearGain = 6.0f;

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
            if (_bgmPlayer != null && GodotObject.IsInstanceValid(_bgmPlayer))
            {
                _bgmPlayer.Stream = null;
            }

            if (_sfxPlayer != null && GodotObject.IsInstanceValid(_sfxPlayer))
            {
                _sfxPlayer.Stream = null;
            }
        }
        catch (Exception)
        {
            // 节点销毁阶段忽略异常。
        }

        _bgmStream = null;
        _sfxStream = null;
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
        LogVolumeSnapshot("SFX(hornet_select.ogg)", isBgm: false, fade: 1f);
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
        UpdateVolumes();
        LogVolumeSnapshot("BGM(hornet_select_bgm.ogg)", isBgm: true, fade: 1f);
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
    /// 原版 FMOD 对 master/channel 各平方一次且默认滑条仅 0.5，直接照搬会得到 0.0625（-24 dB），
    /// 导致独立 AudioStreamPlayer 播放的正常素材极小声；
    /// 这里改为把默认 0.5 归一化为 1.0 倍增益，再叠加各轨基准 dB（SfxGainDb / BgmGainDb）与防削波上限。
    /// </summary>
    private void UpdateVolumes()
    {
        float master = ReadSetting(static s => s.VolumeMaster);
        float sfx = ReadSetting(static s => s.VolumeSfx);
        float bgm = ReadSetting(static s => s.VolumeBgm);

        if (_sfxPlayer != null)
        {
            _sfxPlayer.VolumeDb = ToDb(ComputeSfxLinearGain(master, sfx));
        }

        if (_bgmPlayer != null)
        {
            _bgmPlayer.VolumeDb = ToDb(ComputeBgmLinearGain(master, bgm) * _bgmFade);
        }
    }

    /// <summary>把 0~1 滑条值按 0.5=1.0 倍归一化（0=静音，1.0 最大相当于 2 倍），避免默认音量被过度衰减。</summary>
    private static float NormalizeSlider(float value)
    {
        return Mathf.Clamp(value / DefaultSliderValue, 0f, 2f);
    }

    /// <summary>音效轨道最终线性增益（含基准 SfxGainDb 与防削波上限）。</summary>
    private static float ComputeSfxLinearGain(float master, float sfx)
    {
        float gain = NormalizeSlider(master) * NormalizeSlider(sfx) * Mathf.DbToLinear(SfxGainDb);
        return Mathf.Min(gain, SfxMaxLinearGain);
    }

    /// <summary>BGM 轨道最终线性增益（含基准 BgmGainDb 与防削波上限，不含淡入淡出系数）。</summary>
    private static float ComputeBgmLinearGain(float master, float bgm)
    {
        float gain = NormalizeSlider(master) * NormalizeSlider(bgm) * Mathf.DbToLinear(BgmGainDb);
        return Mathf.Min(gain, BgmMaxLinearGain);
    }

    /// <summary>播放时向 godot.log 输出一行音量核对日志（读取到的游戏设置值与最终 VolumeDb）。</summary>
    private void LogVolumeSnapshot(string label, bool isBgm, float fade)
    {
        float master = ReadSetting(static s => s.VolumeMaster);
        float sfx = ReadSetting(static s => s.VolumeSfx);
        float bgm = ReadSetting(static s => s.VolumeBgm);
        float linearGain = isBgm
            ? ComputeBgmLinearGain(master, bgm) * Mathf.Clamp(fade, 0f, 1f)
            : ComputeSfxLinearGain(master, sfx);
        float baseGainDb = isBgm ? BgmGainDb : SfxGainDb;
        Log.Info($"[SilksongMod] {label} 音量: settings(master={master:F2}, sfx={sfx:F2}, bgm={bgm:F2}) baseGain={baseGainDb:+0.0;-0.0;0.0}dB linearGain={linearGain:F4} -> VolumeDb={ToDb(linearGain):F2}dB");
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
            AudioStream? stream = ResourceLoader.Load<AudioStream>(path, null, ResourceLoader.CacheMode.Reuse);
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
