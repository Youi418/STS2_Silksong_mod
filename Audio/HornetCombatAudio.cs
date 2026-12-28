using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Saves;

namespace SilksongMod.Audio;

/// <summary>
/// 大黄蜂（Hornet）战斗音效统一播放入口：
/// - 全部使用全局 <see cref="AudioStreamPlayer"/>（严禁 AudioStreamPlayer2D 距离衰减）；
/// - 复用与选人音频一致的音量换算：默认滑条 0.5 归一化为 1.0 倍线性增益，叠加基准增益与防削波上限；
/// - 每次播放向 godot.log 输出一行简短音量调试日志；
/// - 通过 <see cref="ResourceLoader.Exists"/> 检测素材，缺失时静默跳过，零报错。
/// </summary>
public static class HornetCombatAudio
{
    private const string ControllerNodeName = "SilksongModHornetCombatAudio";

    private static HornetCombatAudioController? _controller;

    /// <summary>按需预热单条战斗音效流（使用 CacheMode.Reuse，由当前牌组轻预热调用）。</summary>
    public static void PreloadSfx(string? sfxPath)
    {
        if (string.IsNullOrWhiteSpace(sfxPath))
        {
            return;
        }

        try
        {
            EnsureController()?.PreloadSfx(sfxPath);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 预热大黄蜂战斗音效失败（已忽略） {sfxPath}: {ex.Message}");
        }
    }

    /// <summary>释放战斗音效缓存强引用（战斗结束与退出时调用）。</summary>
    public static void ReleaseCachedStreams()
    {
        if (_controller != null && GodotObject.IsInstanceValid(_controller))
        {
            _controller.ReleaseCachedStreams();
        }
    }

    /// <summary>
    /// 若音频资源存在则播放；路径为空或资源缺失时静默跳过（不影响战斗流程）。
    /// <paramref name="gainOffsetDb"/> 为单条音效相对基准增益的微调（dB，默认 0，不影响其他音效）。
    /// </summary>
    public static void PlaySfxIfExists(string? sfxPath, float gainOffsetDb = 0f)
    {
        if (string.IsNullOrWhiteSpace(sfxPath))
        {
            return;
        }

        try
        {
            if (!ResourceLoader.Exists(sfxPath))
            {
                return;
            }

            EnsureController()?.PlaySfx(sfxPath, gainOffsetDb);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂战斗音效失败（已忽略） {sfxPath}: {ex.Message}");
        }
    }

    /// <summary>
    /// 读取当前游戏设置下与 <see cref="PlaySfxIfExists"/> 完全一致的 SFX 音量（dB），
    /// 供纹章界面等独立 <see cref="AudioStreamPlayer"/> 复用的长生命周期音频使用。
    /// </summary>
    public static float GetSfxVolumeDb(float gainOffsetDb = 0f)
    {
        return HornetCombatAudioController.ComputeVolumeDb(gainOffsetDb);
    }

    private static HornetCombatAudioController? EnsureController()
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

        HornetCombatAudioController? existing = parent.GetNodeOrNull<HornetCombatAudioController>(ControllerNodeName);
        if (existing != null && GodotObject.IsInstanceValid(existing))
        {
            _controller = existing;
            return existing;
        }

        var controller = new HornetCombatAudioController
        {
            Name = ControllerNodeName
        };
        parent.AddChild(controller);
        _controller = controller;
        return controller;
    }
}

/// <summary>
/// 持久挂载在 NGame（或场景树根）下的全局战斗音效节点：持有若干全局 AudioStreamPlayer 轮询播放，
/// 避免连续出牌时互相打断；按游戏设置实时换算每次播放的 VolumeDb。
/// </summary>
internal partial class HornetCombatAudioController : Node
{
    /// <summary>可同时播放的音效通道数（足够容纳多段法术连发与命中音不互相截断）。</summary>
    private const int VoiceCount = 8;

    private const float DefaultSliderValue = 0.5f;
    private const float MinLinearGain = 0.0001f;
    private const float SilentDb = -80f;

    /// <summary>
    /// 音效基准增益（dB）。素材已按综合响度约 -12 LUFS、真峰值 ≤ -1 dBFS 归一化，
    /// 0 dB 基准下默认音量与原版 SFX 持平且不削波。
    /// </summary>
    private const float SfxGainDb = 0f;

    /// <summary>音效线性增益上限（0 dB）：滑条拉满时也不超过素材自身已受控的峰值。</summary>
    private const float SfxMaxLinearGain = 1.0f;

    private readonly List<AudioStreamPlayer> _players = [];
    private readonly Dictionary<string, AudioStream> _streamCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _pathExistsCache = new(StringComparer.Ordinal);
    private int _nextPlayerIndex;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        EnsurePlayers();
    }

    public override void _ExitTree()
    {
        ReleaseCachedStreams();
        base._ExitTree();
    }

    public void ReleaseCachedStreams()
    {
        foreach (AudioStreamPlayer player in _players)
        {
            if (player != null && GodotObject.IsInstanceValid(player))
            {
                player.Stop();
                player.Stream = null;
            }
        }

        _streamCache.Clear();
    }

    public void PreloadSfx(string sfxPath)
    {
        if (string.IsNullOrWhiteSpace(sfxPath))
        {
            return;
        }

        LoadStream(sfxPath);
    }

    public void PlaySfx(string sfxPath, float gainOffsetDb = 0f)
    {
        EnsurePlayers();
        AudioStream? stream = LoadStream(sfxPath);
        if (stream == null || _players.Count == 0)
        {
            return;
        }

        AudioStreamPlayer? player = PickPlayer();
        if (player == null || !GodotObject.IsInstanceValid(player))
        {
            return;
        }

        float volumeDb = ComputeVolumeDb(gainOffsetDb);
        try
        {
            player.Stop();
            player.Stream = stream;
            player.VolumeDb = volumeDb;
            player.Play();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放战斗音效节点失败（已忽略） {sfxPath}: {ex.Message}");
        }
    }

    private void EnsurePlayers()
    {
        if (_players.Count > 0)
        {
            bool allValid = true;
            foreach (AudioStreamPlayer existing in _players)
            {
                if (existing == null || !GodotObject.IsInstanceValid(existing))
                {
                    allValid = false;
                    break;
                }
            }

            if (allValid)
            {
                return;
            }

            _players.Clear();
        }

        for (int i = 0; i < VoiceCount; i++)
        {
            var player = new AudioStreamPlayer
            {
                Name = $"HornetCombatSfxPlayer{i}",
                Bus = "Master",
                VolumeDb = SilentDb
            };
            AddChild(player);
            _players.Add(player);
        }
    }

    /// <summary>优先选择当前未播放的通道，全部占用时按固定顺序轮换（确定性，不使用随机数）。</summary>
    private AudioStreamPlayer? PickPlayer()
    {
        for (int i = 0; i < _players.Count; i++)
        {
            int index = (_nextPlayerIndex + i) % _players.Count;
            AudioStreamPlayer candidate = _players[index];
            if (!candidate.Playing)
            {
                _nextPlayerIndex = (index + 1) % _players.Count;
                return candidate;
            }
        }

        int fallbackIndex = _nextPlayerIndex % _players.Count;
        _nextPlayerIndex = (fallbackIndex + 1) % _players.Count;
        return _players[fallbackIndex];
    }

    private AudioStream? LoadStream(string sfxPath)
    {
        if (_streamCache.TryGetValue(sfxPath, out AudioStream? cached)
            && cached != null
            && GodotObject.IsInstanceValid(cached))
        {
            return cached;
        }

        _streamCache.Remove(sfxPath);
        if (!_pathExistsCache.TryGetValue(sfxPath, out bool exists))
        {
            exists = ResourceLoader.Exists(sfxPath);
            _pathExistsCache[sfxPath] = exists;
        }

        if (!exists)
        {
            return null;
        }

        try
        {
            AudioStream? stream = ResourceLoader.Load<AudioStream>(sfxPath, null, ResourceLoader.CacheMode.Reuse);
            if (stream == null)
            {
                return null;
            }

            switch (stream)
            {
                case AudioStreamOggVorbis ogg:
                    ogg.Loop = false;
                    break;
                case AudioStreamMP3 mp3:
                    mp3.Loop = false;
                    break;
            }

            _streamCache[sfxPath] = stream;
            return stream;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 加载战斗音效资源失败 {sfxPath}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 与选人音频一致的音量换算：
    /// master/sfx 滑条各自按 0.5=1.0 归一化（0 静音，1.0=2 倍），叠乘基准增益后夹在防削波上限内。
    /// 不照搬 FMOD 的 master² × channel² 双重平方衰减。
    /// </summary>
    private static float ComputeSfxLinearGain(float master, float sfx, float gainOffsetDb = 0f)
    {
        float gain = NormalizeSlider(master) * NormalizeSlider(sfx) * Mathf.DbToLinear(SfxGainDb + gainOffsetDb);
        return Mathf.Min(gain, SfxMaxLinearGain);
    }

    private static float NormalizeSlider(float value)
    {
        return Mathf.Clamp(value / DefaultSliderValue, 0f, 2f);
    }

    internal static float ComputeVolumeDb(float gainOffsetDb = 0f)
    {
        float master = ReadSetting(static s => s.VolumeMaster);
        float sfx = ReadSetting(static s => s.VolumeSfx);
        float linearGain = ComputeSfxLinearGain(master, sfx, gainOffsetDb);
        return linearGain <= MinLinearGain ? SilentDb : Mathf.LinearToDb(linearGain);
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
}
