using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace SilksongMod.Vfx;

/// <summary>
/// 大黄蜂通用场景级战斗 VFX 播放层（纯表现层，绝不修改战斗逻辑状态，不使用任何随机数接口）：
/// 1. 弹道飞行：PlayProjectile（浮现 → 悬停 → 高速飞向目标 → 命中爆发）；
/// 2. 贯穿 / 冲刺：PlayBeam（沿起点→终点连线自动旋转对准并播放贯穿序列帧，可选叠加飞刃）；
/// 3. 目标 / 区域挂载：PlayAtPosition / PlayOnTarget / PlayOnEnemySide；
/// 4. 常驻标记：AttachPersistentMarker / RemovePersistentMarker。
/// 所有节点挂载在 <see cref="NCombatRoom.CombatVfxContainer"/>（后层使用 BackCombatVfxContainer），
/// 播放结束自动 QueueFree()，并统一附带安全兜底超时自毁；切房/战斗结束时由 NCombatRoom 自动回收。
/// </summary>
public static class HornetCombatVfx
{
    private const string AnimationName = "play";
    private const string GrowingIntroAnimationName = "intro";
    private const string GrowingLoopAnimationName = "loop";
    private const int MaxSequenceFrames = 120;

    private sealed class LoadedFrames
    {
        public SpriteFrames Frames = null!;
        public int FrameCount;
    }

    private sealed class GrowingFrames
    {
        public SpriteFrames Frames = null!;
        public int UniqueFrameCount;
    }

    private static readonly Dictionary<string, LoadedFrames?> FrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, GrowingFrames?> GrowingFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D?> SingleTextureCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<(Creature Target, string Key), HornetPersistentMarkerVfx> PersistentMarkers = new();

    /// <summary>按当前牌组中实际持有的卡牌轻预热对应场景特效（CacheMode.Reuse + 按路径去重）。</summary>
    public static void PreloadForCard(MegaCrit.Sts2.Core.Models.CardModel? card)
    {
        if (card == null)
        {
            return;
        }

        switch (card)
        {
            case SilksongMod.Cards.HornetSilkBladeDash:
                PreloadSequence("sharp_dart/burst", "burst", 25f, false);
                PreloadSequence("thread_storm/slash1", "slash1", 25f, false);
                PreloadSequence("thread_storm/slash2", "slash2", 25f, false);
                break;
            case SilksongMod.Cards.HornetSilkStorm:
                PreloadSequence("thread_storm/flash", "flash", 24f, false);
                PreloadSequence("thread_storm/slash1", "slash1", 25f, false);
                PreloadSequence("thread_storm/slash2", "slash2", 25f, false);
                GetOrBuildGrowingFrames(idx => SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("thread_storm/sphere", "sphere", idx), 22f);
                break;
            case SilksongMod.Cards.HornetSilkSpear:
                PreloadSequence("silk_spear/burst", "burst", 24f, false);
                PreloadSequence("silk_spear/beam", "beam", 24f, false);
                PreloadSequence("silk_spear/thread", "thread", 22f, false);
                GetOrBuildFrames(idx => idx == 0 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("silk_spear/blade", "blade", 0) : string.Empty, 20f, true);
                break;
            case SilksongMod.Cards.HornetCrossStitch:
                PreloadSequence("cross_stitch/stance_flash", "stance_flash", 28f, false);
                PreloadSequence("cross_stitch/parry_thread", "parry_thread", 25f, false);
                PreloadSequence("cross_stitch/clash", "clash", 28f, false);
                PreloadSequence("cross_stitch/slash_impact1", "slash_impact1", 28f, false);
                for (int i = 0; i <= 5; i++)
                {
                    GetOrLoadSingleTexture(SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("cross_stitch/cross_slash", "cross_slash", i));
                }

                break;
            case SilksongMod.Cards.HornetRuneRage:
                PreloadSequence("rune_rage/cast_thread", "cast_thread", 18f, false);
                PreloadSequence("rune_rage/glow_ring", "glow_ring", 18f, false);
                PreloadSequence("rune_rage/sonar_ring", "sonar_ring", 18f, false);
                PreloadSequence("rune_rage/focus_ring", "focus_ring", 18f, false);
                PreloadSequence("rune_rage/rune_mark", "rune_mark", 12f, true);
                PreloadSequence("rune_rage/rune_blast", "rune_blast", 20f, false);
                PreloadSequence("rune_rage/blast_ping", "blast_ping", 22f, false);
                PreloadSequence("rune_rage/blast_threads", "blast_threads", 22f, false);
                break;
            case SilksongMod.Cards.HornetPaleNails:
                PreloadSequence("pale_nails/cast_silk", "cast_silk", 20f, false);
                PreloadSequence("pale_nails/impact", "impact", 20f, false);
                PreloadSequence("pale_nails/slash_impact2", "slash_impact2", 28f, false);
                GetOrBuildFrames(idx => idx <= 6 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", idx) : string.Empty, 24f, false);
                GetOrBuildFrames(idx => idx < 5 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", 7 + idx) : string.Empty, 12f, true);
                GetOrBuildFrames(idx => idx == 0 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", 12) : string.Empty, 24f, true);
                break;
        }
    }

    private static void PreloadSequence(string dir, string prefix, float fps, bool loop)
    {
        GetOrBuildFrames(idx => SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame(dir, prefix, idx), fps, loop);
    }

    /// <summary>释放全部静态 VFX 资源强引用与常驻标记（战斗结束与退出时调用，防止 Texture RID 泄漏）。</summary>
    public static void ReleaseCachedResources()
    {
        ClearAllPersistentMarkers();
        FrameCache.Clear();
        GrowingFrameCache.Clear();
        SingleTextureCache.Clear();
    }

    private static bool CheckPathExistsCached(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (!PathExistsCache.TryGetValue(path, out bool exists))
        {
            exists = ResourceLoader.Exists(path);
            PathExistsCache[path] = exists;
        }

        return exists;
    }

    private static Texture2D? GetOrLoadSingleTexture(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (SingleTextureCache.TryGetValue(path, out Texture2D? cached))
        {
            if (cached == null || IsValid(cached))
            {
                return cached;
            }
        }

        if (!CheckPathExistsCached(path))
        {
            SingleTextureCache[path] = null;
            return null;
        }

        Texture2D? tex = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        SingleTextureCache[path] = tex;
        return tex;
    }

    // ===== 公共基础设施 =====

    /// <summary>战斗前景 VFX 容器（TestMode 或未进入战斗房间时返回 null）。</summary>
    public static Control? GetCombatVfxContainer()
    {
        if (TestMode.IsOn)
        {
            return null;
        }

        NCombatRoom? room = NCombatRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room))
        {
            return null;
        }

        Control? container = room.CombatVfxContainer;
        return container != null && GodotObject.IsInstanceValid(container) ? container : null;
    }

    /// <summary>战斗后景 VFX 容器（用于 backLayer 效果）。</summary>
    public static Control? GetBackCombatVfxContainer()
    {
        if (TestMode.IsOn)
        {
            return null;
        }

        NCombatRoom? room = NCombatRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room))
        {
            return null;
        }

        Control? container = room.BackCombatVfxContainer;
        return container != null && GodotObject.IsInstanceValid(container) ? container : null;
    }

    /// <summary>单个生物的中心 / 受击点世界坐标（<c>NCreature.VfxSpawnPosition</c>）。</summary>
    public static Vector2? GetCreatureCenter(Creature? creature)
    {
        if (creature == null || TestMode.IsOn)
        {
            return null;
        }

        NCreature? node = creature.GetCreatureNode();
        if (node == null || !GodotObject.IsInstanceValid(node))
        {
            return null;
        }

        return node.VfxSpawnPosition;
    }

    /// <summary>敌群几何中心世界坐标（<c>VfxCmd.GetSideCenter(CombatSide.Enemy, combatState)</c>）。</summary>
    public static Vector2? GetEnemySideCenter(ICombatState? combatState)
    {
        if (combatState == null || TestMode.IsOn)
        {
            return null;
        }

        Vector2? center = VfxCmd.GetSideCenter(CombatSide.Enemy, combatState);
        if (!center.HasValue)
        {
            return null;
        }

        Vector2 value = center.Value;
        return float.IsFinite(value.X) && float.IsFinite(value.Y) ? value : null;
    }

    /// <summary>指定序列帧是否存在（仅检测首帧 _00.png 并缓存结果，零重复扫盘）。</summary>
    public static bool HasFrames(Func<int, string> framePathFactory)
    {
        try
        {
            string firstPath = framePathFactory(0);
            return CheckPathExistsCached(firstPath);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ===== 模式 1：弹道飞行 =====

    /// <summary>
    /// 弹道飞行模式：在 startPos 生成 → 播 appearFrames 并转向 endPos →（可选 hoverFrames 循环悬停）
    /// hoverDuration → 切 flyFrames 经 Tween 高频飞至 endPos → 抵达后在 endPos 生成 impactFrames 并销毁本体。
    /// <paramref name="spriteFacesLeft"/> 表示源图尖端默认朝左（此时旋转 = 方向角 + π，使尖端严格指向目标）。
    /// 返回从调用到命中爆发的预计耗时（秒），供调用方用 <c>Cmd.CustomScaledWait</c> 对齐伤害结算。
    /// </summary>
    public static float PlayProjectile(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string>? appearFrames = null,
        Func<int, string>? flyFrames = null,
        Func<int, string>? impactFrames = null,
        float hoverDuration = 0f,
        float travelDuration = 0.13f,
        float fps = 16f,
        float scale = 1f,
        bool spriteFacesLeft = true,
        Func<int, string>? hoverFrames = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? appear = appearFrames != null ? GetOrBuildFrames(appearFrames, fps, loop: false) : null;
            LoadedFrames? hover = hoverFrames != null ? GetOrBuildFrames(hoverFrames, fps, loop: true) : null;
            LoadedFrames? fly = flyFrames != null ? GetOrBuildFrames(flyFrames, fps, loop: false) : null;
            LoadedFrames? impact = impactFrames != null ? GetOrBuildFrames(impactFrames, fps, loop: false) : null;
            if (appear == null && fly == null)
            {
                return 0f;
            }

            var root = new Node2D { Name = "HornetVfxProjectile" };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
            };
            root.AddChild(sprite);
            root.GlobalPosition = startPos;

            Vector2 delta = endPos - startPos;
            if (delta.LengthSquared() > 0.0001f)
            {
                // 源图尖端朝左（方向角 π）时，旋转 = 方向角 + π；朝右时旋转 = 方向角。
                root.Rotation = delta.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f);
            }

            root.Scale = Vector2.One * scale;

            float appearDuration = appear != null ? appear.FrameCount / Mathf.Max(1f, fps) : 0f;
            float hoverSeconds = Mathf.Max(0f, hoverDuration);
            float travelSeconds = Mathf.Max(0.01f, travelDuration);
            float totalDelay = appearDuration + hoverSeconds + (fly != null ? travelSeconds : 0f);

            if (appear != null)
            {
                sprite.SpriteFrames = appear.Frames;
                sprite.Play(new StringName(AnimationName));
            }

            ScheduleSafetyFree(root, totalDelay + 1.5f);

            Action beginHover = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion() || hover == null || hoverSeconds <= 0f)
                {
                    return;
                }

                sprite.SpriteFrames = hover.Frames;
                sprite.Play(new StringName(AnimationName));
            };

            Action startFly = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                {
                    return;
                }

                if (fly == null)
                {
                    root.QueueFree();
                    return;
                }

                sprite.SpriteFrames = fly.Frames;
                sprite.Play(new StringName(AnimationName));

                Tween tween = root.CreateTween();
                tween.TweenProperty(root, "global_position", endPos, travelSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.Finished += () =>
                {
                    if (!IsValid(root))
                    {
                        return;
                    }

                    root.QueueFree();
                    if (impact != null)
                    {
                        Control? impactContainer = GetCombatVfxContainer();
                        if (impactContainer != null)
                        {
                            SpawnSprite(impactContainer, endPos, impact, fps, scale, 0f, loops: 1);
                        }
                    }
                };
            };

            if (appearDuration > 0.001f)
            {
                ScheduleAfter(root, appearDuration, beginHover);
                ScheduleAfter(root, appearDuration + hoverSeconds, startFly);
            }
            else
            {
                beginHover();
                if (hoverSeconds > 0.001f)
                {
                    ScheduleAfter(root, hoverSeconds, startFly);
                }
                else
                {
                    startFly();
                }
            }

            return totalDelay;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayProjectile 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    // ===== 模式 2：贯穿 / 冲刺 =====

    /// <summary>
    /// 贯穿 / 冲刺模式：沿 startPos → endPos 连线中点自动旋转对准并播放贯穿序列帧，播完 AnimationFinished 自动销毁；
    /// <paramref name="fitLength"/> 为 true 时按连线距离自动缩放；可选叠加沿同路线高速飞出的飞刃序列帧。
    /// </summary>
    public static bool PlayBeam(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string> beamFrames,
        float fps = 20f,
        float scale = 1f,
        bool spriteFacesLeft = true,
        bool fitLength = false,
        Func<int, string>? bladeFrames = null,
        float bladeTravelDuration = 0.12f,
        bool bladeFacesLeft = false,
        float bladeScale = 1f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return false;
        }

        try
        {
            Vector2 delta = endPos - startPos;
            float distance = delta.Length();
            if (distance <= 0.01f)
            {
                return false;
            }

            bool beamPlayed = false;
            LoadedFrames? beam = GetOrBuildFrames(beamFrames, fps, loop: false);
            if (beam != null)
            {
                float useScale = fitLength ? Mathf.Clamp(distance / 520f, 0.8f, 2.6f) : scale;
                var root = new Node2D { Name = "HornetVfxBeam" };
                container.AddChildSafely(root);
                if (IsValid(root) && root.GetParent() != null)
                {
                    root.GlobalPosition = (startPos + endPos) * 0.5f;
                    root.Rotation = delta.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f);
                    root.Scale = Vector2.One * useScale;

                    var sprite = new AnimatedSprite2D
                    {
                        Name = "Sprite",
                        Centered = true,
                        SpriteFrames = beam.Frames,
                    };
                    root.AddChild(sprite);
                    sprite.Position = Vector2.Zero;
                    sprite.Play(new StringName(AnimationName));

                    Node2D capturedRoot = root;
                    AnimatedSprite2D capturedSprite = sprite;
                    sprite.AnimationFinished += () =>
                    {
                        if (IsValid(capturedRoot) && !capturedRoot.IsQueuedForDeletion())
                        {
                            capturedRoot.QueueFree();
                        }
                    };
                    ScheduleSafetyFree(root, beam.FrameCount / Mathf.Max(1f, fps) + 1.0f);
                    beamPlayed = true;
                }
            }

            if (bladeFrames != null)
            {
                PlayProjectile(
                    startPos,
                    endPos,
                    appearFrames: null,
                    flyFrames: bladeFrames,
                    impactFrames: null,
                    hoverDuration: 0f,
                    travelDuration: Mathf.Max(0.02f, bladeTravelDuration),
                    fps: fps,
                    scale: bladeScale,
                    spriteFacesLeft: bladeFacesLeft);
            }

            return beamPlayed;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayBeam 失败（已忽略）: {ex.Message}");
            return false;
        }
    }

    // ===== 扩散光环（Tween 缩放扩散 + 透明度淡出） =====

    /// <summary>
    /// 扩散光环模式：在 <paramref name="position"/> 生成单帧或序列帧节点，Tween 并行执行缩放扩散
    /// （startScale → endScale，Quad/Out）与透明度淡出（modulate:a: startAlpha → 0f），
    /// Tween.Finished 自动 QueueFree 并附带安全超时兜底（供符文之怒声纳扩散光环使用）。
    /// </summary>
    public static Node2D? PlayExpandingRing(
        Vector2 position,
        Func<int, string> frames,
        float startScale = 0.35f,
        float endScale = 1.95f,
        float duration = 0.38f,
        float startAlpha = 1f,
        float fps = 18f,
        float rotationRadians = 0f,
        bool backLayer = false)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: false);
            if (loaded == null)
            {
                return null;
            }

            var root = new Node2D
            {
                Name = "HornetVfxExpandingRing",
                Scale = Vector2.One * startScale,
                Rotation = rotationRadians,
                Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(startAlpha, 0f, 1f)),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                return null;
            }

            root.GlobalPosition = position;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            float safeDuration = Mathf.Max(0.01f, duration);
            Tween tween = root.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(root, "scale", Vector2.One * endScale, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(root, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            ScheduleSafetyFree(root, safeDuration + 1.0f);
            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayExpandingRing 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    // ===== 弹性膨胀循环球（原版 Sphere Ball/Grow：0.8→1.7 膨胀 + 0001..0008 循环 + 缩回 1.2 淡出） =====

    /// <summary>
    /// 在 <paramref name="position"/> 生成序列帧节点：先播首帧（第 0 帧）一次，随后循环第 1 帧至末帧；
    /// 同时以 Quad/Out 在 <paramref name="growDuration"/> 内从 <paramref name="startScale"/> 弹性膨胀到
    /// <paramref name="targetScale"/>，保持 <paramref name="holdDuration"/> 后在 <paramref name="endDuration"/>
    /// 内缩回 <paramref name="endScale"/> 并淡出至透明，随后 QueueFree（附带安全超时自毁）。
    /// </summary>
    public static Node2D? PlayGrowingLoop(
        Vector2 position,
        Func<int, string> frames,
        float startScale = 0.8f,
        float targetScale = 1.7f,
        float growDuration = 0.25f,
        float holdDuration = 0.55f,
        float endScale = 1.2f,
        float fps = 20f,
        float endDuration = 0.08f,
        bool backLayer = false)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            float safeFps = Mathf.Max(1f, fps);
            GrowingFrames? loaded = GetOrBuildGrowingFrames(frames, safeFps);
            if (loaded == null)
            {
                return null;
            }

            var root = new Node2D
            {
                Name = "HornetVfxGrowingLoop",
                Scale = Vector2.One * Mathf.Max(0.01f, startScale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return null;
            }

            root.GlobalPosition = position;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);

            StringName introKey = new(GrowingIntroAnimationName);
            StringName loopKey = new(GrowingLoopAnimationName);
            Node2D capturedRoot = root;
            AnimatedSprite2D capturedSprite = sprite;

            // 先完整播放单帧 intro（0000），随后切入循环 loop（0001..末帧）。
            Action startLoopIfIntroDone = () =>
            {
                if (!IsValid(capturedRoot) || capturedRoot.IsQueuedForDeletion()
                    || !IsValid(capturedSprite) || capturedSprite.IsQueuedForDeletion())
                {
                    return;
                }

                if (capturedSprite.Animation == introKey)
                {
                    capturedSprite.Play(loopKey);
                }
            };
            sprite.AnimationFinished += startLoopIfIntroDone;
            sprite.Play(introKey);
            // 单帧动画兼容兜底：即使未触发 AnimationFinished，也在 1/fps 后切循环。
            ScheduleAfter(root, 1f / safeFps, startLoopIfIntroDone);

            float safeGrow = Mathf.Max(0.01f, growDuration);
            float safeHold = Mathf.Max(0f, holdDuration);
            float safeEnd = Mathf.Max(0.01f, endDuration);
            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "scale", Vector2.One * Mathf.Max(0.01f, targetScale), safeGrow)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            if (safeHold > 0.001f)
            {
                tween.TweenInterval(safeHold);
            }

            tween.TweenProperty(root, "scale", Vector2.One * Mathf.Max(0.01f, endScale), safeEnd)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Parallel().TweenProperty(root, "modulate:a", 0f, safeEnd)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(capturedRoot) && !capturedRoot.IsQueuedForDeletion())
                {
                    capturedRoot.QueueFree();
                }
            };

            ScheduleSafetyFree(root, safeGrow + safeHold + safeEnd + 1.0f);
            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayGrowingLoop 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    // ===== 模式 3：目标 / 区域挂载 =====

    public static AnimatedSprite2D? PlayAtPosition(
        Vector2 position,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        int loops = 1,
        bool backLayer = false,
        Vector2? scaleVector = null)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            int safeLoops = Mathf.Max(1, loops);
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: safeLoops > 1);
            if (loaded == null)
            {
                return null;
            }

            AnimatedSprite2D? sprite = SpawnSprite(container, position, loaded, fps, scale, rotationRadians, safeLoops);
            if (sprite != null && IsValid(sprite) && scaleVector.HasValue)
            {
                sprite.Scale = scaleVector.Value;
            }

            return sprite;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayAtPosition 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    public static AnimatedSprite2D? PlayOnTarget(
        Creature? target,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        int loops = 1,
        bool backLayer = false)
    {
        Vector2? position = GetCreatureCenter(target);
        return position.HasValue
            ? PlayAtPosition(position.Value, frames, fps, scale, rotationRadians, loops, backLayer)
            : null;
    }

    public static AnimatedSprite2D? PlayOnEnemySide(
        ICombatState? combatState,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        int loops = 1,
        bool backLayer = false)
    {
        Vector2? position = GetEnemySideCenter(combatState);
        return position.HasValue
            ? PlayAtPosition(position.Value, frames, fps, scale, rotationRadians, loops, backLayer)
            : null;
    }

    /// <summary>
    /// 苍白之爪专用弹道模式（还原原版 Hornet Finger Blade：浮现 → 扇形角度悬停 → 转向目标并短暂后坐蓄力 → 发射回调 → 高速飞向目标 → 命中回调）。
    /// 返回从调用起到命中目标的预计总耗时（秒）。
    /// </summary>
    public static float PlayRecoilProjectile(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string>? appearFrames,
        Func<int, string>? hoverFrames,
        Func<int, string> flyFrames,
        Func<int, string>? impactFrames = null,
        float idleAngleRadians = 0f,
        float hoverDuration = 0.18f,
        float recoilDistance = 32f,
        float recoilDuration = 0.16f,
        float travelDuration = 0.18f,
        float fps = 20f,
        float scale = 1f,
        bool spriteFacesLeft = true,
        Action? onLaunch = null,
        Action? onImpact = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            float safeFps = Mathf.Max(1f, fps);
            LoadedFrames? appear = appearFrames != null ? GetOrBuildFrames(appearFrames, safeFps, loop: false) : null;
            LoadedFrames? hover = hoverFrames != null ? GetOrBuildFrames(hoverFrames, 12f, loop: true) : null;
            LoadedFrames? fly = GetOrBuildFrames(flyFrames, safeFps, loop: true);
            LoadedFrames? impact = impactFrames != null ? GetOrBuildFrames(impactFrames, 20f, loop: false) : null;

            if (appear == null && fly == null)
            {
                return 0f;
            }

            Vector2 delta = endPos - startPos;
            Vector2 dir = delta.LengthSquared() > 0.01f ? delta.Normalized() : Vector2.Right;
            float aimAngle = dir.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f);
            float appearSeconds = appear != null ? appear.FrameCount / safeFps : 0f;
            float hoverSeconds = Mathf.Max(0f, hoverDuration);
            float recoilSeconds = Mathf.Max(0.02f, recoilDuration);
            float travelSeconds = Mathf.Max(0.04f, travelDuration);
            float totalDelay = appearSeconds + hoverSeconds + recoilSeconds + travelSeconds;

            var root = new Node2D
            {
                Name = "HornetVfxRecoilProjectile",
                Scale = Vector2.One * scale,
                Rotation = idleAngleRadians,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                return 0f;
            }

            root.GlobalPosition = startPos;

            LoadedFrames initial = appear ?? hover ?? fly!;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = initial.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            ScheduleSafetyFree(root, totalDelay + 1.5f);

            Action beginHover = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                {
                    return;
                }

                if (hover != null)
                {
                    sprite.SpriteFrames = hover.Frames;
                    sprite.Play(new StringName(AnimationName));
                }
            };

            Action beginRecoilAndFly = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                {
                    return;
                }

                Vector2 recoilPos = startPos - dir * Mathf.Max(0f, recoilDistance);
                Tween recoilTween = root.CreateTween();
                recoilTween.SetParallel(true);
                recoilTween.TweenProperty(root, "rotation", aimAngle, recoilSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                recoilTween.TweenProperty(root, "global_position", recoilPos, recoilSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                recoilTween.Finished += () =>
                {
                    if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                    {
                        return;
                    }

                    onLaunch?.Invoke();

                    if (fly != null)
                    {
                        sprite.SpriteFrames = fly.Frames;
                        sprite.Play(new StringName(AnimationName));
                    }

                    Tween flyTween = root.CreateTween();
                    flyTween.TweenProperty(root, "global_position", endPos, travelSeconds)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                    flyTween.Finished += () =>
                    {
                        if (!IsValid(root))
                        {
                            return;
                        }

                        root.QueueFree();
                        onImpact?.Invoke();
                        if (impact != null)
                        {
                            Control? impactContainer = GetCombatVfxContainer();
                            if (impactContainer != null)
                            {
                                SpawnSprite(impactContainer, endPos, impact, 20f, scale, 0f, loops: 1);
                            }
                        }
                    };
                };
            };

            if (appearSeconds > 0.001f)
            {
                ScheduleAfter(root, appearSeconds, beginHover);
            }
            else
            {
                beginHover();
            }

            ScheduleAfter(root, appearSeconds + hoverSeconds, beginRecoilAndFly);
            return totalDelay;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayRecoilProjectile 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 十字绣原版连斩（还原 Hornet_cross_slash_extra 3 轨叠合）：
    /// 在 <paramref name="center"/> 播放首帧角色蓄斩姿势（0000）以及双层交错十字斩击帧（0001→0002→0004→0005），
    /// 总时长约 0.58s（乘以 <paramref name="durationScale"/>），播完自动销毁。
    /// </summary>
    public static float PlayCrossSlashStyle(
        Vector2 center,
        Func<int, string> crossSlashFrames,
        float scale = 0.85f,
        float durationScale = 1.15f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            float safeScale = Mathf.Max(0.5f, durationScale);
            Dictionary<int, Texture2D> texCache = [];
            for (int i = 0; i <= 5; i++)
            {
                Texture2D? tex = GetOrLoadSingleTexture(crossSlashFrames(i));
                if (tex != null)
                {
                    texCache[i] = tex;
                }
            }

            if (texCache.Count == 0)
            {
                return 0f;
            }

            var root = new Node2D
            {
                Name = "HornetVfxCrossSlashStyle",
                Scale = Vector2.One * scale,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                return 0f;
            }

            root.GlobalPosition = center;

            var charLayer = new Sprite2D { Name = "HornetCharacter", Centered = true, Visible = false };
            var art1Layer = new Sprite2D { Name = "HornetArt1", Centered = true, Visible = false };
            var art2Layer = new Sprite2D { Name = "HornetArt2", Centered = true, Visible = false };
            root.AddChild(charLayer);
            root.AddChild(art1Layer);
            root.AddChild(art2Layer);

            void ScheduleLayer(Sprite2D layer, float timeSec, int frameIdx, Vector2 offset, float rotDeg)
            {
                Action apply = () =>
                {
                    if (!IsValid(root) || root.IsQueuedForDeletion() || !IsValid(layer))
                    {
                        return;
                    }

                    if (frameIdx < 0 || !texCache.TryGetValue(frameIdx, out Texture2D? tex))
                    {
                        layer.Visible = false;
                        return;
                    }

                    layer.Texture = tex;
                    layer.Position = offset;
                    layer.Rotation = Mathf.DegToRad(rotDeg);
                    layer.Visible = true;
                };

                if (timeSec <= 0.001f)
                {
                    apply();
                }
                else
                {
                    ScheduleAfter(root, timeSec * safeScale, apply);
                }
            }

            // 轨道 1：Hornet_character（首帧 0000 闪现）
            ScheduleLayer(charLayer, 0.000f, 0, Vector2.Zero, 0f);
            ScheduleLayer(charLayer, 0.055f, -1, Vector2.Zero, 0f);

            // 轨道 2：Hornet_art（原版 0001→0002→空→0004→0005→空→0001→0002→0004→0005→空）
            ScheduleLayer(art1Layer, 0.036f, 1, new Vector2(-18f, -10f), -6f);
            ScheduleLayer(art1Layer, 0.078f, 2, new Vector2(-8f, -6f), -4f);
            ScheduleLayer(art1Layer, 0.125f, -1, Vector2.Zero, 0f);
            ScheduleLayer(art1Layer, 0.179f, 4, new Vector2(18f, 6f), 5f);
            ScheduleLayer(art1Layer, 0.222f, 5, new Vector2(24f, 10f), 7f);
            ScheduleLayer(art1Layer, 0.268f, -1, Vector2.Zero, 0f);
            ScheduleLayer(art1Layer, 0.321f, 1, new Vector2(8f, -14f), -10f);
            ScheduleLayer(art1Layer, 0.365f, 2, new Vector2(16f, -8f), -6f);
            ScheduleLayer(art1Layer, 0.405f, 4, new Vector2(28f, 4f), 6f);
            ScheduleLayer(art1Layer, 0.450f, 5, new Vector2(36f, 8f), 8f);
            ScheduleLayer(art1Layer, 0.520f, -1, Vector2.Zero, 0f);

            // 轨道 3：Hornet_art2（交错叠加，制造高速十字连斩的残影密度）
            ScheduleLayer(art2Layer, 0.107f, 1, new Vector2(14f, 12f), 14f);
            ScheduleLayer(art2Layer, 0.150f, 2, new Vector2(8f, 8f), 10f);
            ScheduleLayer(art2Layer, 0.195f, -1, Vector2.Zero, 0f);
            ScheduleLayer(art2Layer, 0.225f, 4, new Vector2(-14f, 14f), -14f);
            ScheduleLayer(art2Layer, 0.268f, 5, new Vector2(-18f, 16f), -12f);
            ScheduleLayer(art2Layer, 0.310f, -1, Vector2.Zero, 0f);

            float totalDuration = 0.54f * safeScale;
            ScheduleAfter(root, totalDuration + 0.05f, () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            });
            ScheduleSafetyFree(root, totalDuration + 1.0f);
            return totalDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayCrossSlashStyle 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    // ===== 模式 4：常驻标记 =====

    /// <summary>
    /// 为指定目标挂载常驻循环微标（例如燃烧符文）。同一 (target, markerKey) 重复挂载会先移除旧标记；
    /// 目标死亡或节点失效时由标记节点自动清理。
    /// </summary>
    public static HornetPersistentMarkerVfx? AttachPersistentMarker(
        Creature? target,
        string markerKey,
        Func<int, string> frames,
        float fps = 12f,
        float scale = 1f,
        Vector2? offset = null)
    {
        if (target == null || target.IsDead || string.IsNullOrWhiteSpace(markerKey) || TestMode.IsOn)
        {
            return null;
        }

        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            RemovePersistentMarker(target, markerKey);
            Vector2? center = GetCreatureCenter(target);
            if (!center.HasValue)
            {
                return null;
            }

            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: true);
            if (loaded == null)
            {
                return null;
            }

            Vector2 useOffset = offset ?? Vector2.Zero;
            var marker = new HornetPersistentMarkerVfx
            {
                Name = "HornetPersistentMarker",
                TargetCreature = target,
                MarkerKey = markerKey,
                Offset = useOffset,
            };
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * scale,
            };
            marker.AddChild(sprite);
            container.AddChildSafely(marker);
            if (!IsValid(marker) || marker.GetParent() == null)
            {
                return null;
            }

            marker.GlobalPosition = center.Value + useOffset;
            sprite.Play(new StringName(AnimationName));
            PersistentMarkers[(target, markerKey)] = marker;
            return marker;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] AttachPersistentMarker 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    public static void RemovePersistentMarker(Creature? target, string markerKey)
    {
        if (target == null || string.IsNullOrWhiteSpace(markerKey))
        {
            return;
        }

        (Creature Target, string Key) key = (target, markerKey);
        if (!PersistentMarkers.TryGetValue(key, out HornetPersistentMarkerVfx? marker))
        {
            return;
        }

        PersistentMarkers.Remove(key);
        if (IsValid(marker) && !marker.IsQueuedForDeletion())
        {
            marker.QueueFree();
        }
    }

    public static void ClearAllPersistentMarkers()
    {
        foreach (HornetPersistentMarkerVfx marker in PersistentMarkers.Values)
        {
            if (IsValid(marker) && !marker.IsQueuedForDeletion())
            {
                marker.QueueFree();
            }
        }

        PersistentMarkers.Clear();
    }

    internal static void OnPersistentMarkerCleaned(Creature? target, string markerKey, HornetPersistentMarkerVfx node)
    {
        if (target == null || string.IsNullOrWhiteSpace(markerKey))
        {
            return;
        }

        (Creature Target, string Key) key = (target, markerKey);
        if (PersistentMarkers.TryGetValue(key, out HornetPersistentMarkerVfx? existing) && ReferenceEquals(existing, node))
        {
            PersistentMarkers.Remove(key);
        }
    }

    // ===== 内部辅助 =====

    private static LoadedFrames? GetOrBuildFrames(Func<int, string> framePathFactory, float fps, bool loop)
    {
        string firstPath;
        try
        {
            firstPath = framePathFactory(0);
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(firstPath))
        {
            return null;
        }

        // 先用首帧路径 + 第二帧特征 + fps + loop 查缓存，O(1) 命中直接返回，绝不先循环扫盘。
        string secondPath = string.Empty;
        try
        {
            secondPath = framePathFactory(1);
        }
        catch (Exception)
        {
            secondPath = string.Empty;
        }

        float safeFps = Mathf.Max(1f, fps);
        string cacheKey = $"{firstPath}|{secondPath}@{safeFps:F2}:{(loop ? "L" : "O")}";
        if (FrameCache.TryGetValue(cacheKey, out LoadedFrames? cached))
        {
            if (cached == null || IsValid(cached.Frames))
            {
                return cached;
            }
        }

        List<string> paths = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path;
            try
            {
                path = i == 0 ? firstPath : framePathFactory(i);
            }
            catch (Exception)
            {
                break;
            }

            if (!CheckPathExistsCached(path))
            {
                break;
            }

            paths.Add(path);
        }

        if (paths.Count == 0)
        {
            FrameCache[cacheKey] = null;
            return null;
        }

        SpriteFrames frames = new();
        StringName animKey = new(AnimationName);
        frames.AddAnimation(animKey);
        frames.SetAnimationSpeed(animKey, safeFps);
        frames.SetAnimationLoop(animKey, loop);

        int frameCount = 0;
        foreach (string path in paths)
        {
            // 按路径去重复用同一份 Texture2D（CacheMode.Reuse），不因 FPS 不同重复解码。
            Texture2D? texture = GetOrLoadSingleTexture(path);
            if (texture == null)
            {
                continue;
            }

            frames.AddFrame(animKey, texture, 1.0f);
            frameCount++;
        }

        if (frameCount == 0)
        {
            FrameCache[cacheKey] = null;
            return null;
        }

        var loaded = new LoadedFrames
        {
            Frames = frames,
            FrameCount = frameCount,
        };
        FrameCache[cacheKey] = loaded;
        return loaded;
    }

    private static GrowingFrames? GetOrBuildGrowingFrames(Func<int, string> framePathFactory, float fps)
    {
        string firstPath;
        try
        {
            firstPath = framePathFactory(0);
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(firstPath))
        {
            return null;
        }

        float safeFps = Mathf.Max(1f, fps);
        string cacheKey = $"grow#{firstPath}@{safeFps:F2}";
        if (GrowingFrameCache.TryGetValue(cacheKey, out GrowingFrames? cached))
        {
            if (cached == null || IsValid(cached.Frames))
            {
                return cached;
            }
        }

        List<string> paths = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path;
            try
            {
                path = i == 0 ? firstPath : framePathFactory(i);
            }
            catch (Exception)
            {
                break;
            }

            if (!CheckPathExistsCached(path))
            {
                break;
            }

            paths.Add(path);
        }

        if (paths.Count < 2)
        {
            GrowingFrameCache[cacheKey] = null;
            return null;
        }

        SpriteFrames frames = new();
        StringName introKey = new(GrowingIntroAnimationName);
        StringName loopKey = new(GrowingLoopAnimationName);
        frames.AddAnimation(introKey);
        frames.SetAnimationSpeed(introKey, safeFps);
        frames.SetAnimationLoop(introKey, false);
        frames.AddAnimation(loopKey);
        frames.SetAnimationSpeed(loopKey, safeFps);
        frames.SetAnimationLoop(loopKey, true);

        int loopFrameCount = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            Texture2D? texture = GetOrLoadSingleTexture(paths[i]);
            if (texture == null)
            {
                if (i == 0)
                {
                    GrowingFrameCache[cacheKey] = null;
                    return null;
                }

                continue;
            }

            if (i == 0)
            {
                frames.AddFrame(introKey, texture, 1.0f);
            }
            else
            {
                frames.AddFrame(loopKey, texture, 1.0f);
                loopFrameCount++;
            }
        }

        if (frames.GetFrameCount(introKey) == 0 || loopFrameCount == 0)
        {
            GrowingFrameCache[cacheKey] = null;
            return null;
        }

        var loaded = new GrowingFrames
        {
            Frames = frames,
            UniqueFrameCount = paths.Count,
        };
        GrowingFrameCache[cacheKey] = loaded;
        return loaded;
    }

    private static AnimatedSprite2D? SpawnSprite(
        Control container,
        Vector2 position,
        LoadedFrames loaded,
        float fps,
        float scale,
        float rotationRadians,
        int loops)
    {
        if (!IsValid(container))
        {
            return null;
        }

        var sprite = new AnimatedSprite2D
        {
            Name = "HornetSpellVfx",
            Centered = true,
            SpriteFrames = loaded.Frames,
            Rotation = rotationRadians,
            Scale = Vector2.One * scale,
        };
        container.AddChildSafely(sprite);
        if (!IsValid(sprite) || sprite.GetParent() == null)
        {
            return null;
        }

        sprite.GlobalPosition = position;
        sprite.Play(new StringName(AnimationName));

        float duration = loaded.FrameCount / Mathf.Max(1f, fps);
        if (loops <= 1)
        {
            if (loaded.FrameCount <= 1)
            {
                ScheduleSafetyFree(sprite, Mathf.Max(0.05f, duration) + 0.05f);
            }
            else
            {
                AnimatedSprite2D captured = sprite;
                sprite.AnimationFinished += () =>
                {
                    if (IsValid(captured) && !captured.IsQueuedForDeletion())
                    {
                        captured.QueueFree();
                    }
                };
                ScheduleSafetyFree(sprite, duration + 1.0f);
            }
        }
        else
        {
            ScheduleSafetyFree(sprite, duration * Mathf.Max(1, loops) + 0.15f);
        }

        return sprite;
    }

    private static void ScheduleSafetyFree(Node node, float timeoutSeconds)
    {
        if (!IsValid(node))
        {
            return;
        }

        if (!node.IsInsideTree())
        {
            if (!node.IsQueuedForDeletion())
            {
                node.QueueFree();
            }

            return;
        }

        // 绑定到目标节点自身 Tween：节点提前 QueueFree 或切房销毁时自动清理，不留全局 SceneTreeTimer。
        Tween tween = node.CreateTween();
        tween.TweenInterval(Math.Max(0.05f, timeoutSeconds));
        tween.Finished += () =>
        {
            if (IsValid(node) && !node.IsQueuedForDeletion())
            {
                node.QueueFree();
            }
        };
    }

    private static void ScheduleAfter(Node owner, float delaySeconds, Action action)
    {
        if (!IsValid(owner))
        {
            return;
        }

        if (delaySeconds <= 0.001f)
        {
            action();
            return;
        }

        if (!owner.IsInsideTree())
        {
            return;
        }

        // 绑定到 owner 自身 Tween：owner 销毁时自动取消回调，避免悬空定时器与闭包泄漏。
        Tween tween = owner.CreateTween();
        tween.TweenInterval(delaySeconds);
        tween.Finished += () =>
        {
            if (IsValid(owner) && !owner.IsQueuedForDeletion())
            {
                action();
            }
        };
    }

    private static bool IsValid(GodotObject? obj)
    {
        return obj != null && GodotObject.IsInstanceValid(obj);
    }
}

/// <summary>
/// 常驻标记节点：持续跟随目标生物中心，目标死亡或节点失效时自动清理并通知 <see cref="HornetCombatVfx"/>。
/// </summary>
public partial class HornetPersistentMarkerVfx : Node2D
{
    public Creature? TargetCreature { get; set; }

    public string MarkerKey { get; set; } = string.Empty;

    public Vector2 Offset { get; set; }

    private bool _cleaned;

    public override void _Process(double delta)
    {
        if (TargetCreature == null || TargetCreature.IsDead)
        {
            Cleanup();
            return;
        }

        bool combatInProgress;
        try
        {
            combatInProgress = CombatManager.Instance.IsInProgress;
        }
        catch (Exception)
        {
            combatInProgress = true;
        }

        if (!combatInProgress)
        {
            Cleanup();
            return;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(TargetCreature);
        if (!center.HasValue)
        {
            Cleanup();
            return;
        }

        GlobalPosition = center.Value + Offset;
    }

    public override void _ExitTree()
    {
        HornetCombatVfx.OnPersistentMarkerCleaned(TargetCreature, MarkerKey, this);
    }

    private void Cleanup()
    {
        if (_cleaned)
        {
            return;
        }

        _cleaned = true;
        HornetCombatVfx.OnPersistentMarkerCleaned(TargetCreature, MarkerKey, this);
        if (GodotObject.IsInstanceValid(this) && !IsQueuedForDeletion())
        {
            QueueFree();
        }
    }
}
