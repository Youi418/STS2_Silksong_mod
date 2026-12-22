using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using SilksongMod.Assets;
using SilksongMod.Audio;

namespace SilksongMod.Characters;

/// <summary>
/// 大黄蜂战斗视觉根节点脚本（非 Spine 路线）。
/// %Visuals/SpriteRoot 作为本体 AnimatedSprite2D 与 %WeaponVfx 的共用容器统一做水平镜像：
/// 《丝之歌》原始序列帧默认朝左，因此 facingRight=true 时容器 scale.x = -1 实现默认朝右；
/// %Bounds、%CenterPos、%IntentPos 均位于该容器之外，不受镜像影响。
/// 另提供运行时动态序列帧播放：首次播放某个动作/特效名时按 _00、_01… 扫描磁盘帧并动态注册到
/// AnimatedSprite2D / %WeaponVfx 的 SpriteFrames（loop=false），播完自动切回 Idle / 隐藏；
/// 素材缺失时静默回退 Idle，零报错。
/// </summary>
public partial class HornetCreatureVisuals : NCreatureVisuals
{
    private const string SpriteRootPath = "Visuals/SpriteRoot";
    private const string BodySpritePath = SpriteRootPath + "/AnimatedSprite2D";
    private const string IdleAnimation = "Idle";
    private const int MaxSequenceFrames = 240;

    private bool _facingRight = true;
    private Node2D? _spriteRoot;
    private bool _bodyFinishedConnected;
    private bool _vfxFinishedConnected;

    /// <summary>本体序列帧节点（节点名固定为 AnimatedSprite2D，便于 RitsuLib 后端自动发现）。</summary>
    public AnimatedSprite2D? BodySprite => GetNodeOrNull<AnimatedSprite2D>(BodySpritePath);

    /// <summary>独立的武器/刀光特效层，与本体同处 %SpriteRoot 下，会随朝向同步翻转。</summary>
    public AnimatedSprite2D? WeaponVfx => GetNodeOrNull<AnimatedSprite2D>("%WeaponVfx");

    /// <summary>当前是否朝右（默认 true，面向战场右侧敌人）。</summary>
    public bool FacingRight => _facingRight;

    public override void _Ready()
    {
        base._Ready();
        SetFacingRight(true);
        EnsureVfxDefaults();
    }

    /// <summary>
    /// 设置大黄蜂朝向：true 朝右（默认，面朝右侧敌人），false 朝左（背对右侧敌人）。
    /// 仅翻转同时承载本体与 %WeaponVfx 的容器 %SpriteRoot，不触碰 %Bounds / %CenterPos / %IntentPos；
    /// 子节点 position.x 已抵消序列帧画布中心偏移，翻转后双脚中心仍稳定落在 x = 0。
    /// </summary>
    public void SetFacingRight(bool facingRight)
    {
        _facingRight = facingRight;
        Node2D? root = ResolveSpriteRoot();
        if (root != null)
        {
            root.Scale = new Vector2(facingRight ? -1f : 1f, 1f);
        }
    }

    /// <summary>磁盘上是否存在指定战斗动作的本体序列帧（至少 _00）。</summary>
    public static bool HasBodyFrames(string animName)
    {
        return !string.IsNullOrWhiteSpace(animName)
               && ResourceLoader.Exists(SilksongAssetPaths.HornetCombatAnimFrame(animName, 0));
    }

    /// <summary>磁盘上是否存在指定战斗特效的序列帧（至少 _00）。</summary>
    public static bool HasVfxFrames(string vfxName)
    {
        return !string.IsNullOrWhiteSpace(vfxName)
               && ResourceLoader.Exists(SilksongAssetPaths.HornetCombatVfxFrame(vfxName, 0));
    }

    /// <summary>
    /// 便捷入口：为指定生物播放大黄蜂战斗动作 / 刀光特效 / 音效（供卡牌与规则层调用）。
    /// 视觉节点不存在（如非大黄蜂视觉或测试模式）时安全跳过；音效独立通过 <see cref="HornetCombatAudio"/> 播放。
    /// </summary>
    public static void TryPlayForCreature(
        Creature? creature,
        string animName,
        string? vfxName = null,
        string? sfxPath = null,
        float fps = 12f)
    {
        if (creature != null)
        {
            try
            {
                NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
                if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                    && GodotObject.IsInstanceValid(visuals))
                {
                    visuals.PlayCombatAction(animName, vfxName, fps);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[SilksongMod] 播放大黄蜂战斗动作失败（已忽略） {animName}: {ex.Message}");
            }
        }

        if (!string.IsNullOrEmpty(sfxPath))
        {
            HornetCombatAudio.PlaySfxIfExists(sfxPath);
        }
    }

    /// <summary>
    /// 运行时动态播放战斗动作与可选刀光特效：
    /// 首次播放 animName 时扫描 .../creature_visuals/hornet/{animName}/{animName}_00.png（递增直到不存在），
    /// 找到帧则动态注册到本体 SpriteFrames（loop=false）并播放，播完通过 AnimationFinished 切回 "Idle"；
    /// 找不到帧则静默保持 "Idle"。vfxName 同理扫描 .../vfx/characters/hornet/{vfxName}/ 并在 %WeaponVfx 同步播放，
    /// 播完隐藏，不存在则不显示。
    /// </summary>
    public void PlayCombatAction(string animName, string? vfxName = null, float fps = 12f)
    {
        try
        {
            PlayBodyAction(animName, fps);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体动作失败（已忽略） {animName}: {ex.Message}");
        }

        try
        {
            PlayVfxAction(vfxName, fps);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂刀光特效失败（已忽略） {vfxName}: {ex.Message}");
        }
    }

    private void PlayBodyAction(string animName, float fps)
    {
        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(animName)
            || string.Equals(animName, IdleAnimation, StringComparison.Ordinal)
            || !HasBodyFrames(animName))
        {
            body.Play(new StringName(IdleAnimation));
            return;
        }

        SpriteFrames? frames = body.SpriteFrames;
        if (frames == null)
        {
            return;
        }

        StringName animKey = new(animName);
        if (!frames.HasAnimation(animKey))
        {
            List<Texture2D> textures = LoadFrameSequence(
                frameIndex => SilksongAssetPaths.HornetCombatAnimFrame(animName, frameIndex));
            if (textures.Count == 0)
            {
                body.Play(new StringName(IdleAnimation));
                return;
            }

            frames.AddAnimation(animKey);
            foreach (Texture2D texture in textures)
            {
                frames.AddFrame(animKey, texture, 1.0f);
            }

            frames.SetAnimationSpeed(animKey, fps);
            frames.SetAnimationLoop(animKey, false);
        }

        if (!_bodyFinishedConnected)
        {
            body.AnimationFinished += OnBodyAnimationFinished;
            _bodyFinishedConnected = true;
        }

        body.Play(animKey);
    }

    private void PlayVfxAction(string? vfxName, float fps)
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx == null || !GodotObject.IsInstanceValid(vfx))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(vfxName) || !HasVfxFrames(vfxName))
        {
            vfx.Stop();
            vfx.Visible = false;
            return;
        }

        SpriteFrames? frames = vfx.SpriteFrames;
        if (frames == null)
        {
            frames = new SpriteFrames();
            vfx.SpriteFrames = frames;
        }

        StringName vfxKey = new(vfxName);
        if (!frames.HasAnimation(vfxKey))
        {
            List<Texture2D> textures = LoadFrameSequence(
                frameIndex => SilksongAssetPaths.HornetCombatVfxFrame(vfxName, frameIndex));
            if (textures.Count == 0)
            {
                vfx.Stop();
                vfx.Visible = false;
                return;
            }

            frames.AddAnimation(vfxKey);
            foreach (Texture2D texture in textures)
            {
                frames.AddFrame(vfxKey, texture, 1.0f);
            }

            frames.SetAnimationSpeed(vfxKey, fps);
            frames.SetAnimationLoop(vfxKey, false);
        }

        if (!_vfxFinishedConnected)
        {
            vfx.AnimationFinished += OnVfxAnimationFinished;
            _vfxFinishedConnected = true;
        }

        vfx.Visible = true;
        vfx.Play(vfxKey);
    }

    private void OnBodyAnimationFinished()
    {
        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        if (!string.Equals(body.Animation, IdleAnimation, StringComparison.Ordinal))
        {
            body.Play(new StringName(IdleAnimation));
        }
    }

    private void OnVfxAnimationFinished()
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx == null || !GodotObject.IsInstanceValid(vfx))
        {
            return;
        }

        vfx.Stop();
        vfx.Visible = false;
    }

    private void EnsureVfxDefaults()
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx != null && GodotObject.IsInstanceValid(vfx))
        {
            vfx.Visible = false;
        }
    }

    /// <summary>
    /// 按 _00、_01… 顺序扫描并加载序列帧贴图，直到资源不存在或加载失败；
    /// 使用 CacheMode.Ignore 自持贴图，避免被全局资源缓存回收后继续引用已销毁对象。
    /// </summary>
    private static List<Texture2D> LoadFrameSequence(Func<int, string> pathForFrame)
    {
        List<Texture2D> textures = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path = pathForFrame(i);
            if (!ResourceLoader.Exists(path))
            {
                break;
            }

            Texture2D? texture;
            try
            {
                texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Ignore);
            }
            catch (Exception)
            {
                break;
            }

            if (texture == null)
            {
                break;
            }

            textures.Add(texture);
        }

        return textures;
    }

    private Node2D? ResolveSpriteRoot()
    {
        if (_spriteRoot != null && GodotObject.IsInstanceValid(_spriteRoot))
        {
            return _spriteRoot;
        }

        _spriteRoot = GetNodeOrNull<Node2D>("%SpriteRoot") ?? GetNodeOrNull<Node2D>(SpriteRootPath);
        return _spriteRoot;
    }
}
