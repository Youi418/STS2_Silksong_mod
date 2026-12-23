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

    /// <summary>当前战斗动作帧缓存（采用 CacheMode.Reuse，战斗结束与退出时统一释放强引用）。</summary>
    private static readonly Dictionary<string, List<Texture2D>> SharedBodyFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Texture2D>> SharedVfxFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);

    private bool _facingRight = true;
    private Node2D? _spriteRoot;
    private bool _bodyFinishedConnected;
    private bool _vfxFinishedConnected;
    private Tween? _visualMoveTween;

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

    public override void _ExitTree()
    {
        KillVisualMoveTween();
        base._ExitTree();
    }

    /// <summary>
    /// 按当前玩家牌组实际持有的卡牌轻预热本体动作、场景特效与音效（避免一次性加载未持有的 380 张图）。
    /// </summary>
    public static void PreloadForPlayerDeck(MegaCrit.Sts2.Core.Entities.Players.Player? player)
    {
        if (player == null)
        {
            return;
        }

        try
        {
            HashSet<Type> seenTypes = [];
            IEnumerable<MegaCrit.Sts2.Core.Models.CardModel>? deckCards = player.Deck?.Cards;
            if (deckCards == null)
            {
                return;
            }

            foreach (MegaCrit.Sts2.Core.Models.CardModel card in deckCards)
            {
                if (card == null || !seenTypes.Add(card.GetType()))
                {
                    continue;
                }

                PreloadForCard(card);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 按牌组轻预热大黄蜂战斗素材失败（已忽略）: {ex.Message}");
        }
    }

    private static void PreloadForCard(MegaCrit.Sts2.Core.Models.CardModel card)
    {
        switch (card)
        {
            case SilksongMod.Cards.HornetCrestAttackCard:
            case SilksongMod.Cards.HornetSwiftNeedleDash:
            case SilksongMod.Cards.HornetCrestChargeSlashCard:
                GetOrLoadBodyFrames("hunter_attack");
                GetOrLoadVfxFrames("hunter_attack_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterAttackSfx);
                break;
            case SilksongMod.Cards.HornetDefend:
            case SilksongMod.Cards.HornetSwiftStep:
            case SilksongMod.Cards.HornetSpiderClimb:
                GetOrLoadBodyFrames("hornet_defend");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetDefendSfx);
                break;
            case SilksongMod.Cards.HornetCrestBindCard:
                GetOrLoadBodyFrames("hunter_bind");
                GetOrLoadVfxFrames("hunter_bind_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterBindSfx);
                break;
            case SilksongMod.Cards.HornetSilkAscension:
            case SilksongMod.Cards.HornetMemoryNeedolin:
                GetOrLoadBodyFrames("hunter_bind");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterBindSfx);
                break;
            case SilksongMod.Cards.HornetSilkBladeDash:
                GetOrLoadBodyFrames("sharp_dart_antic");
                GetOrLoadBodyFrames("sharp_dart_charge");
                GetOrLoadBodyFrames("sharp_dart_recover");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SharpDartAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkBladeDashSfx);
                break;
            case SilksongMod.Cards.HornetSilkStorm:
                GetOrLoadBodyFrames("silk_storm_antic");
                GetOrLoadBodyFrames("silk_storm_attack");
                GetOrLoadBodyFrames("silk_storm_end");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkStormSfx);
                break;
            case SilksongMod.Cards.HornetSilkSpear:
                GetOrLoadBodyFrames("silk_spear_antic");
                GetOrLoadBodyFrames("silk_spear_throwing");
                GetOrLoadBodyFrames("silk_spear_catch");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearCatchSfx);
                break;
            case SilksongMod.Cards.HornetCrossStitch:
                GetOrLoadBodyFrames("cross_stitch_stance");
                GetOrLoadBodyFrames("cross_stitch_clash");
                GetOrLoadBodyFrames("cross_stitch_skid");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchPrepareSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchParrySfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchSlashSfx);
                break;
            case SilksongMod.Cards.HornetRuneRage:
                GetOrLoadBodyFrames("rune_rage");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.RuneRageSfx);
                break;
            case SilksongMod.Cards.HornetPaleNails:
                GetOrLoadBodyFrames("pale_nails");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsShootSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(0));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(1));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(2));
                break;
        }

        SilksongMod.Vfx.HornetCombatVfx.PreloadForCard(card);
    }

    /// <summary>释放静态动作帧缓存强引用（战斗结束与退出时调用，配合 CacheMode.Reuse 避免纹理 RID 泄漏）。</summary>
    public static void ReleaseCachedAssets()
    {
        SharedBodyFrameCache.Clear();
        SharedVfxFrameCache.Clear();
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

    /// <summary>按 Creature 解析大黄蜂战斗视觉节点（非大黄蜂视觉 / 测试模式 / 失效节点返回 null）。</summary>
    public static HornetCreatureVisuals? TryGetForCreature(Creature? creature)
    {
        if (creature == null)
        {
            return null;
        }

        try
        {
            NCreature? creatureNode = creature.GetCreatureNode();
            if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            {
                return null;
            }

            return creatureNode.Visuals is HornetCreatureVisuals visuals && GodotObject.IsInstanceValid(visuals)
                ? visuals
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 将 %Visuals 平滑位移，使大黄蜂身体中心到达 <paramref name="targetGlobalPos"/>（仅改 %Visuals 本地坐标，
    /// 不触碰 NCreature 逻辑坐标 / %Bounds / %CenterPos / %IntentPos 及独立挂载的场景特效）。
    /// </summary>
    public void TweenVisualToGlobalPosition(Vector2 targetGlobalPos, float duration = 0.12f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        Vector2 targetLocalPosition = ResolveVisualsPositionForGlobalCenter(visuals, targetGlobalPos);
        if (duration <= 0f)
        {
            visuals.Position = targetLocalPosition;
            return;
        }

        _visualMoveTween = CreateTween();
        _visualMoveTween.TweenProperty(visuals, "position", targetLocalPosition, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>取消位移 Tween 并平滑将 %Visuals 移回默认本地坐标（Vector2.Zero）。</summary>
    public void RestoreVisualPosition(float duration = 0.12f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        if (duration <= 0f)
        {
            visuals.Position = Vector2.Zero;
            return;
        }

        _visualMoveTween = CreateTween();
        _visualMoveTween.TweenProperty(visuals, "position", Vector2.Zero, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>取消位移 Tween 并立即将 %Visuals 归位（供 finally 在战斗结束/异常中断时兜底）。</summary>
    public void ResetVisualPositionImmediate()
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        visuals.Position = Vector2.Zero;
    }

    /// <summary>仅切换 %Visuals.Visible（供丝刃冲刺隐藏/恢复本体，不影响独立 CombatVfxContainer 特效）。</summary>
    public void SetVisualBodyVisible(bool visible)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Visible = visible;
        }
    }

    private Vector2 ResolveVisualsPositionForGlobalCenter(Node2D visuals, Vector2 targetGlobalPos)
    {
        Vector2 centerOffsetLocal = new(0f, -129f);
        Node2D? centerMarker = GetNodeOrNull<Node2D>("%CenterPos");
        if (centerMarker != null && GodotObject.IsInstanceValid(centerMarker))
        {
            centerOffsetLocal = centerMarker.Position;
        }

        Node2D? parent = visuals.GetParent() as Node2D ?? this;
        return parent.ToLocal(targetGlobalPos) - centerOffsetLocal;
    }

    private void KillVisualMoveTween()
    {
        try
        {
            _visualMoveTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _visualMoveTween = null;
    }

    /// <summary>磁盘上是否存在指定战斗动作的本体序列帧（至少 _00；结果缓存避免重复查盘）。</summary>
    public static bool HasBodyFrames(string animName)
    {
        if (string.IsNullOrWhiteSpace(animName))
        {
            return false;
        }

        return CheckPathExistsCached(SilksongAssetPaths.HornetCombatAnimFrame(animName, 0));
    }

    /// <summary>磁盘上是否存在指定战斗特效的序列帧（至少 _00；结果缓存避免重复查盘）。</summary>
    public static bool HasVfxFrames(string vfxName)
    {
        if (string.IsNullOrWhiteSpace(vfxName))
        {
            return false;
        }

        return CheckPathExistsCached(SilksongAssetPaths.HornetCombatVfxFrame(vfxName, 0));
    }

    private static bool CheckPathExistsCached(string path)
    {
        if (!PathExistsCache.TryGetValue(path, out bool exists))
        {
            exists = ResourceLoader.Exists(path);
            PathExistsCache[path] = exists;
        }

        return exists;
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
        float fps = 12f,
        bool loop = false,
        float sfxGainOffsetDb = 0f)
    {
        if (creature != null)
        {
            try
            {
                NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
                if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                    && GodotObject.IsInstanceValid(visuals))
                {
                    visuals.PlayCombatAction(animName, vfxName, fps, loop);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[SilksongMod] 播放大黄蜂战斗动作失败（已忽略） {animName}: {ex.Message}");
            }
        }

        if (!string.IsNullOrEmpty(sfxPath))
        {
            HornetCombatAudio.PlaySfxIfExists(sfxPath, sfxGainOffsetDb);
        }
    }

    /// <summary>
    /// 运行时动态播放战斗动作与可选刀光特效：
    /// 首次播放 animName 时扫描 .../creature_visuals/hornet/{animName}/{animName}_00.png（递增直到不存在），
    /// 找到帧则动态注册到本体 SpriteFrames 并播放，播完通过 AnimationFinished 切回 "Idle"（loop=false 时）；
    /// 找不到帧则静默保持 "Idle"。vfxName 同理扫描 .../vfx/characters/hornet/{vfxName}/ 并在 %WeaponVfx 同步播放，
    /// 播完隐藏，不存在则不显示。
    /// </summary>
    public void PlayCombatAction(string animName, string? vfxName = null, float fps = 12f, bool loop = false)
    {
        try
        {
            PlayBodyAction(animName, fps, loop);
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

    private void PlayBodyAction(string animName, float fps, bool loop)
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
            List<Texture2D> textures = GetOrLoadBodyFrames(animName);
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
        }

        frames.SetAnimationSpeed(animKey, fps);
        frames.SetAnimationLoop(animKey, loop);

        if (!_bodyFinishedConnected)
        {
            body.AnimationFinished += OnBodyAnimationFinished;
            _bodyFinishedConnected = true;
        }

        body.Stop();
        body.Animation = animKey;
        body.Frame = 0;
        body.FrameProgress = 0f;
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
            List<Texture2D> textures = GetOrLoadVfxFrames(vfxName);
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
        }

        frames.SetAnimationSpeed(vfxKey, fps);
        frames.SetAnimationLoop(vfxKey, false);

        if (!_vfxFinishedConnected)
        {
            vfx.AnimationFinished += OnVfxAnimationFinished;
            _vfxFinishedConnected = true;
        }

        vfx.Stop();
        vfx.Animation = vfxKey;
        vfx.Frame = 0;
        vfx.FrameProgress = 0f;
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

    private static List<Texture2D> GetOrLoadBodyFrames(string animName)
    {
        if (SharedBodyFrameCache.TryGetValue(animName, out List<Texture2D>? cached))
        {
            return cached;
        }

        List<Texture2D> loaded = LoadFrameSequence(
            frameIndex => SilksongAssetPaths.HornetCombatAnimFrame(animName, frameIndex));
        SharedBodyFrameCache[animName] = loaded;
        return loaded;
    }

    private static List<Texture2D> GetOrLoadVfxFrames(string vfxName)
    {
        if (SharedVfxFrameCache.TryGetValue(vfxName, out List<Texture2D>? cached))
        {
            return cached;
        }

        List<Texture2D> loaded = LoadFrameSequence(
            frameIndex => SilksongAssetPaths.HornetCombatVfxFrame(vfxName, frameIndex));
        SharedVfxFrameCache[vfxName] = loaded;
        return loaded;
    }

    /// <summary>
    /// 按 _00、_01… 顺序扫描并加载序列帧贴图（统一使用 CacheMode.Reuse 共享 Godot 原生资源缓存）。
    /// </summary>
    private static List<Texture2D> LoadFrameSequence(Func<int, string> pathForFrame)
    {
        List<Texture2D> textures = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path = pathForFrame(i);
            if (!CheckPathExistsCached(path))
            {
                break;
            }

            Texture2D? texture;
            try
            {
                texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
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
