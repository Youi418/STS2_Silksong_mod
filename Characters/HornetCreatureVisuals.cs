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
    // ---- 红色工具本体动作《丝之歌》源码真值帧率（ToolThrow Q / ToolThrowAlt Q 40 FPS，第 2 帧 0.05s 出手）----
    /// <summary>tool_throw：ToolThrow Q 8 帧（含双拍停帧）@40 FPS = 0.200s，第 2 帧 0.050s 出手。</summary>
    public const float ToolThrowFps = 40f;

    /// <summary>tool_throw_alt：ToolThrowAlt Q 8 帧 @40 FPS = 0.200s，第 2 帧 0.050s 出手。</summary>
    public const float ToolThrowAltFps = 40f;

    /// <summary>linecaster_throw：9 帧 @12 FPS = 0.75s，第 3 帧 0.25s 甩出丝线与钩针。</summary>
    public const float LinecasterThrowFps = 12f;

    /// <summary>webshot_fire_weaver：9 帧 @15 FPS = 0.60s（前 7 帧蓄力，0.44s 开火），仅编织者丝弹使用。</summary>
    public const float WebShotWeaverFps = 15f;

    /// <summary>webshot_fire_quick：3 帧 @12 FPS = 0.25s（1 帧速射，0.08s 开火），熔炉之女 / 建筑师丝弹使用。</summary>
    public const float WebShotQuickFps = 12f;

    // ---- Phase 3C 红色工具《丝之歌》原版专属本体动作帧率 ----
    /// <summary>screw_attack（掘洞钻）：8 帧 @16 FPS = 0.50s。</summary>
    public const float ScrewAttackFps = 16f;

    /// <summary>rosary_cannon_charge / rosary_cannon_shoot（念珠炮）：6 帧 / 5 帧 @18 FPS。</summary>
    public const float RosaryCannonFps = 18f;

    /// <summary>flint_strike（燧石板）：Pt1 6 帧 + Pt2 8 帧 @15 FPS = 0.93s，0.40s 进入 Pt2。</summary>
    public const float FlintStrikeFps = 15f;

    /// <summary>snare_set（陷阱设置器）：Start 4 + Land 5 + End 2 帧 @12 FPS ≈ 0.92s，0.33s 落地。</summary>
    public const float SnareSetFps = 12f;

    /// <summary>flea_brew（跳蚤秘酿）：10 帧 @18 FPS ≈ 0.56s，第 3 帧 0.17s 触发。</summary>
    public const float FleaBrewFps = 18f;

    /// <summary>syringe_inject（生质液瓶）：Syringe_Antic 5 + Hit 3 + End 1 帧 @13 FPS ≈ 0.69s，0.38s 扎入。</summary>
    public const float SyringeInjectFps = 13f;

    /// <summary>女巫纹章缚丝蓄力本体动作：bind_charge_witch（原版 BindCharge_Witch，10 帧 @18 FPS ≈ 0.556s）。</summary>
    public const string BindChargeWitchAnimName = "bind_charge_witch";

    /// <summary>女巫缚丝蓄力本体动作帧率（10 帧 @18 FPS）。</summary>
    public const float BindChargeWitchFps = 18f;

    /// <summary>大黄蜂受击动作（原版 Recoil）：9 帧 @24.24 FPS ≈0.37s，播完自动回 Idle。</summary>
    public const string HurtAnimName = "hornet_hurt";

    /// <summary>大黄蜂受击动作帧率（原版 Recoil 24.24 FPS）。</summary>
    public const float HurtAnimFps = 24.24f;

    /// <summary>大黄蜂原版死亡仰倒蓄爆动作名（Death，16 帧 @12 FPS ≈1.33s，不循环）。</summary>
    public const string DeathAnimName = "death";

    /// <summary>大黄蜂原版 Death 16 帧 @12 FPS（约 1.333s，不循环）。</summary>
    public const float DeathAnimFps = 12f;

    /// <summary>大黄蜂原版死亡动作段 2 动作名（Death_Final，3 帧 @12 FPS ≈0.25s，不循环）。</summary>
    public const string DeathFinalAnimName = "death_final";

    /// <summary>大黄蜂原版 Death_Final 帧率（12 FPS）。</summary>
    public const float DeathFinalAnimFps = 12f;

    /// <summary>Death 16 帧 @12 FPS 完整时长（约 1.333s）。</summary>
    public const float DeathSequenceDuration = 16f / DeathAnimFps;

    /// <summary>Death_Final 3 帧 @12 FPS 完整时长（0.25s）。</summary>
    public const float DeathFinalDuration = 3f / DeathFinalAnimFps;

    /// <summary>死亡瞬间本体水平/垂直抖动基础幅度（px，随蓄爆从 3px 增至 5px）。</summary>
    private const float DeathJitterMinPx = 3f;
    private const float DeathJitterMaxPx = 5f;

    /// <summary>原版 FSM 时间真值：Start 0.40s + Blow 1.85s = 2.25s 爆裂（精准踩中 hornet_death.wav 轰鸣高潮）。</summary>
    public const float DeathExplodeDelay = 2.25f;

    /// <summary>原版 Death 16 帧 @12 FPS（约 1.333s）中第 5..8 帧组成的倒地挣扎循环动画名。</summary>
    public const string DeathStruggleAnimName = "death_struggle";

    /// <summary>颤抖覆盖 T=0 至 T=2.50s（DeathExplodeDelay + DeathFinalDuration）。</summary>
    private const float DeathTremorDuration = DeathExplodeDelay + DeathFinalDuration;

    /// <summary>本体淡出与破茧复活显形的快速淡入时长。</summary>
    private const float DeathBodyFadeDuration = 0.18f;
    private const float ReviveBodyFadeInDuration = 0.15f;

    /// <summary>原版 FSM：Blow 起点 t=0.40s，Pt Strands / Strands 吐丝溢出从此刻启动至 T=2.50s 爆散。</summary>
    private const float DeathStrandsStartDelay = 0.40f;
    private const float DeathStrandsDisperseDuration = 0.24f;
    private const float DeathStrandsMaxAlpha = 1.0f;

    /// <summary>原版 Hero Death Mist Effect：T=0.40s（原版 Blow 同步）双层径向翻涌丝雾淡入，T=2.50s 扩散淡出。</summary>
    private const float DeathMistStartDelay = 0.40f;
    private const float DeathMistFadeInDuration = 0.48f;
    private const float DeathMistFadeOutDuration = 0.28f;
    private const float DeathMistLayer1Speed = 0.44f;
    private const float DeathMistLayer1SizePx = 1080f;
    private const float DeathMistLayer1AngOffset = 0.0f;
    private const float DeathMistLayer1Alpha = 0.48f;
    private const float DeathMistLayer2Speed = 0.30f;
    private const float DeathMistLayer2SizePx = 1280f;
    private const float DeathMistLayer2AngOffset = 0.37f;
    private const float DeathMistLayer2Alpha = 0.36f;
    private const float DeathMistCenterY = -110f;

    /// <summary>原版 Death Flash（Attack Flash 4 帧 @18 FPS）帧率与基准缩放参数。</summary>
    private const float DeathFlashFps = 18f;

    /// <summary>化茧显形相对 Death_Final 结束瞬间（T=2.50s）触发。</summary>
    private const float DeathCocoonAppearDelay = 0.0f;

    /// <summary>丝茧显形 Back.Out 时长。</summary>
    private const float DeathCocoonRevealDuration = 0.28f;

    private const float DeathCocoonStartScale = 0.55f;

    /// <summary>丝茧最终显示缩放：外壳 105×216 ×0.95 = 205.2px 高（目标 190～210px）。</summary>
    private const float DeathCocoonDisplayScale = 0.95f;

    /// <summary>静止丝茧仅由背丝（低透明度 0.35）+ 白壳组成；原版 Core 在静止态禁用隐藏。</summary>
    private const float DeathCocoonBackThreadAlpha = 0.35f;
    private const float DeathCocoonBackThreadScale = 0.55f;

    /// <summary>丝茧常驻悬停振幅 ±5px，完整周期约 2.2s（每四分之一周期 0.55s）。</summary>
    private const float DeathCocoonFloatAmplitude = 5f;
    private const float DeathCocoonFloatQuarterPeriod = 0.55f;

    /// <summary>破茧复活原版 FSM 时序：黑核保持 0.25s → 淡出 0.10s；T=0.35s 本体现身。</summary>
    private const float ReviveCoreHoldDuration = 0.25f;
    private const float ReviveCoreFadeDuration = 0.10f;
    private const float ReviveBodyRevealTime = 0.35f;
    private const float ReviveChunkDuration = 0.80f;
    private const float ReviveWebBurstDuration = 0.70f;
    private const float ReviveSpiderDuration = 0.55f;
    private const float ReviveVfxCleanupSeconds = 1.00f;

    private const int DeathSilkHairCount = 26;
    private const int DeathPtStrandsCount = 68;
    private const int DeathEffectLineInitialCount = 22;
    private const int DeathBlackDotCount = 16;
    private const int ReviveChunkCount = 10;
    private const int ReviveWebBurstCount = 18;
    private const int ReviveSpiderCount = 12;

    /// <summary>死亡/破茧音效增益偏移（相对统一 SFX 基准）。</summary>
    private const float DeathMainSfxGainOffsetDb = -3f;
    private const float DeathVoiceSfxGainOffsetDb = -4f;
    private const float CocoonBreakSfxGainOffsetDb = -2f;
    private const float CocoonHitSfxGainOffsetDb = -9f;

    private const string SpriteRootPath = "Visuals/SpriteRoot";
    private const string BodySpritePath = SpriteRootPath + "/AnimatedSprite2D";
    private const string IdleAnimation = "Idle";
    private const int MaxSequenceFrames = 240;
    private const ulong HurtSfxThrottleIntervalMs = 80;
    private static ulong _lastHurtSfxPlayTicksMs;
    private static readonly Vector2 DeathBurstCenterFallback = new(0f, -129f);

    /// <summary>当前战斗动作帧缓存（采用 CacheMode.Reuse，战斗结束与退出时统一释放强引用）。</summary>
    private static readonly Dictionary<string, List<Texture2D>> SharedBodyFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Texture2D>> SharedVfxFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D> SharedDeathVfxTextureCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Texture2D>> SharedDeathAtlasFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> SharedDeathTextureAdditiveCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, CanvasItemMaterial> SharedDeathAddMaterialCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);

    /// <summary>原版 Custom/ScrollTexture 与 Mist 径向遮罩用的静态 Shader（ReleaseCachedAssets 统一置空释放）。</summary>
    private static Shader? _deathSilkScrollShader;
    private static Shader? _deathWebMistShader;
    private static ImageTexture? _deathBlackDotTexture;

    private bool _facingRight = true;
    private Node2D? _spriteRoot;
    private bool _bodyFinishedConnected;
    private bool _vfxFinishedConnected;
    private Tween? _visualMoveTween;
    private Tween? _bodyFlashTween;
    private Tween? _visualAlphaTween;
    private Tween? _abyssalTween;
    private bool _hasAbyssalBaseline;
    private Vector2 _abyssalBaselinePosition = Vector2.Zero;
    private Vector2 _abyssalBaselineScale = Vector2.One;
    private Color _abyssalBaselineModulate = Colors.White;

    // ---- 死亡演出状态（每名玩家本地纯表现层，不参与任何战斗/联机状态） ----
    private NCreature? _creatureNode;
    private Creature? _boundCreature;
    private Tween? _deathJitterTween;
    private Tween? _deathPhaseOneTween;
    private Tween? _deathExplodeTween;
    private Tween? _deathFinalDelayTween;
    private Tween? _deathFadeTween;
    private Tween? _deathStrandsStartTween;
    private Tween? _deathStrandsConvergeTween;
    private Tween? _deathCocoonAppearTween;
    private Tween? _deathCocoonRevealTween;
    private Tween? _deathCocoonFloatTween;
    private Node2D? _deathVfxRoot;
    private Node2D? _deathCocoonRoot;
    private Node2D? _deathStrandsRoot;
    private Node2D? _deathCocoonBackThread;
    private Node2D? _deathCocoonShell;
    private readonly List<Sprite2D> _deathMistSprites = [];
    private Tween? _deathMistSpawnTween;
    private Tween? _deathMistStartTween;
    private Tween? _deathMistFadeTween;
    // ---- 破茧复活演出状态（原版 Break + Core Dissolve -> 本体现身） ----
    private Node2D? _reviveVfxRoot;
    private Sprite2D? _reviveCoreSprite;
    private Tween? _reviveSequenceTween;
    private Tween? _reviveCoreJitterTween;
    private Tween? _reviveCoreFadeTween;
    private Tween? _reviveBodyFadeTween;
    private Tween? _reviveCleanupTween;
    private bool _reviveSequenceActive;
    private Vector2 _deathBaseVisualPosition = Vector2.Zero;
    private Vector2 _deathBaseVisualScale = Vector2.One;
    private Vector2 _deathCocoonBasePosition = DeathBurstCenterFallback;
    private bool _deathSequenceActive;
    private bool _deathFinalStarted;
    private bool _deathBurstTriggered;
    private bool _deathBodyFaded;
    private bool _deathCocoonShown;
    private int _nextDeathVoiceIndex;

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
        TryBindCreatureEvents();
    }

    public override void _ExitTree()
    {
        UnbindCreatureEvents();
        KillVisualMoveTween();
        KillBodyFlashTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        // 注意：失败结算界面会把视觉根节点 Reparent 到自身（触发 _ExitTree），
        // 此处不能销毁死亡 Tween / _deathVfxRoot / _deathCocoonRoot，否则丝茧会被提前清掉；
        // 节点真正释放时子节点与 Tween 会由 Godot 自动回收。
        base._ExitTree();
    }

    /// <summary>绑定所属 NCreature 的 Creature 死亡/复活事件（向上遍历祖先链，重复调用安全）。</summary>
    private void TryBindCreatureEvents()
    {
        if (_creatureNode == null || !GodotObject.IsInstanceValid(_creatureNode))
        {
            _creatureNode = null;
            for (Node? p = GetParent(); p != null; p = p.GetParent())
            {
                if (p is NCreature nc)
                {
                    _creatureNode = nc;
                    break;
                }
            }
        }

        Creature? entity = _creatureNode?.Entity;
        if (entity == null || ReferenceEquals(entity, _boundCreature))
        {
            return;
        }

        UnbindCreatureEvents();
        _boundCreature = entity;
        _boundCreature.Died += OnEntityDied;
        _boundCreature.Revived += OnEntityRevived;
    }

    private void UnbindCreatureEvents()
    {
        if (_boundCreature != null)
        {
            _boundCreature.Died -= OnEntityDied;
            _boundCreature.Revived -= OnEntityRevived;
            _boundCreature = null;
        }
    }

    private void OnEntityDied(Creature creature)
    {
        if (!ReferenceEquals(creature, _boundCreature) || _deathSequenceActive)
        {
            return;
        }

        try
        {
            StartDeathSequence();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂死亡演出失败（已忽略）: {ex.Message}");
        }
    }

    private void OnEntityRevived(Creature creature)
    {
        if (!ReferenceEquals(creature, _boundCreature))
        {
            return;
        }

        try
        {
            PlayReviveFromCocoonSequence();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放破茧复活演出失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>便捷入口：按生物触发一次短暂的淡蓝色本体闪光（生质液瓶扎入瞬间使用）。</summary>
    public static void TryFlashBodyForCreature(Creature? creature, Color color, float duration = 0.30f)
    {
        if (creature == null)
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.PlayBodyFlash(color, duration);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体闪光失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>本体帧短暂染色闪光并平滑恢复白色（纯表现层）。</summary>
    public void PlayBodyFlash(Color color, float duration = 0.30f)
    {
        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        KillBodyFlashTween();
        body.Modulate = color;
        _bodyFlashTween = body.CreateTween();
        _bodyFlashTween.TweenProperty(body, "modulate", Colors.White, Mathf.Max(0.05f, duration))
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void KillBodyFlashTween()
    {
        try
        {
            _bodyFlashTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _bodyFlashTween = null;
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

            // 所有大黄蜂战斗固定轻预热受击动作、真实 takeHit 物理音与 7 条受击人声（零战斗卡顿）。
            GetOrLoadBodyFrames(HurtAnimName);
            HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetHurtSfx);
            foreach (string voicePath in SilksongAssetPaths.HornetHurtVoiceSfxPaths)
            {
                HornetCombatAudio.PreloadSfx(voicePath);
            }

            // 原版死亡/破茧固定素材轻预热：Death / Death_Final 序列帧、Pt Strands / Strands / 爆丝线 /
            // 破茧碎块 / 小蜘蛛精灵表、背丝与丝茧外壳/内核，以及死亡主音效、4 条死亡人声与破茧音效。
            GetOrLoadBodyFrames(DeathAnimName);
            GetOrLoadBodyFrames(DeathFinalAnimName);
            GetOrLoadDeathWebParticleFrames();
            GetOrLoadDeathSilkHairTexture();
            GetOrLoadDeathBlastLineFrames();
            GetOrLoadDeathFlashFrames();
            GetOrLoadDeathWebMistTexture();
            GetOrLoadDeathCocoonChunkFrames();
            GetOrLoadDeathSpiderFrames();
            GetOrLoadDeathBackThreadTexture();
            GetOrLoadDeathCocoonCoreTexture();
            GetOrLoadDeathCocoonShellTexture();
            _ = GetOrCreateDeathSilkScrollShader();
            _ = GetOrCreateDeathWebMistShader();
            _ = GetOrCreateDeathBlackDotTexture();
            HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetDeathSfx);
            foreach (string deathVoicePath in SilksongAssetPaths.HornetDeathVoiceSfxPaths)
            {
                HornetCombatAudio.PreloadSfx(deathVoicePath);
            }
            HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetCocoonBreakSfx);
            HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetCocoonHitSfx);

            // 女巫缚丝专属素材仅在玩家持有女巫纹章时轻预热（覆盖纹章切换/储备缚丝触发的场景）。
            if (player.GetRelic<SilksongMod.Relics.HornetWitchCrest>() != null)
            {
                PreloadWitchBindAssets();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 按牌组轻预热大黄蜂战斗素材失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>女巫缚丝专属轻预热：蓄力本体 10 帧、原版黑藤甩抽 11 帧与爆裂音效。</summary>
    private static void PreloadWitchBindAssets()
    {
        GetOrLoadBodyFrames(BindChargeWitchAnimName);
        HornetCombatAudio.PreloadSfx(SilksongAssetPaths.WitchBindVineBurstSfx);
        SilksongMod.Vfx.HornetCombatVfx.PreloadWitchBindVfx();
    }

    private static void PreloadForCard(MegaCrit.Sts2.Core.Models.CardModel card)
    {
        switch (card)
        {
            // ---- Phase 2C 八大纹章 [纹章]攻击：按牌组持有的具体纹章仅预热对应 1 套挥砍序列帧与专属音效 ----
            case SilksongMod.Cards.HornetHunterAttack:
                PreloadCrestSlash(
                    "crest_hunter_slash",
                    "crest_hunter_slash_vfx",
                    SilksongAssetPaths.CrestHunterSlashSfx);
                break;
            case SilksongMod.Cards.HornetReaperAttack:
                PreloadCrestSlash(
                    "crest_reaper_slash",
                    "crest_reaper_slash_vfx",
                    SilksongAssetPaths.CrestReaperSlashSfx);
                break;
            case SilksongMod.Cards.HornetWandererAttack:
                PreloadCrestSlash(
                    "crest_wanderer_slash",
                    "crest_wanderer_slash_vfx",
                    SilksongAssetPaths.CrestWandererSlash1Sfx,
                    SilksongAssetPaths.CrestWandererSlash2Sfx);
                break;
            case SilksongMod.Cards.HornetBeastAttack:
                PreloadCrestSlash(
                    "crest_beast_slash",
                    "crest_beast_slash_vfx",
                    SilksongAssetPaths.CrestBeastSlashSfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("crest_beast_rage_slash_vfx");
                break;
            case SilksongMod.Cards.HornetWitchAttack:
                PreloadCrestSlash(
                    "crest_witch_slash",
                    "crest_witch_slash_vfx",
                    SilksongAssetPaths.CrestWitchSlashSfx);
                break;
            case SilksongMod.Cards.HornetArchitectAttack:
                PreloadCrestSlash(
                    "crest_architect_slash",
                    "crest_architect_slash_vfx",
                    SilksongAssetPaths.CrestArchitectStab1Sfx,
                    SilksongAssetPaths.CrestArchitectStab2Sfx,
                    SilksongAssetPaths.CrestArchitectStab3Sfx);
                break;
            case SilksongMod.Cards.HornetShamanAttack:
                PreloadCrestSlash(
                    "crest_shaman_slash",
                    null,
                    SilksongAssetPaths.CrestShamanSlashSfx);
                break;
            case SilksongMod.Cards.HornetSeafarerAttack:
                PreloadCrestSlash(
                    "crest_seafarer_slash",
                    "crest_seafarer_slash_vfx",
                    SilksongAssetPaths.CrestSeafarerSlashSfx,
                    SilksongAssetPaths.CrestSeafarerRendSfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("crest_seafarer_tear_vfx");
                break;
            // ---- Phase 2D 八大纹章 [纹章]蓄力斩：按牌组持有的具体蓄力斩子类仅预热对应 1 套本体帧、特效帧与音效 ----
            case SilksongMod.Cards.HornetHunterChargeSlash:
                PreloadCrestSlash(
                    "charge_hunter_slash",
                    "crest_hunter_slash_vfx",
                    SilksongAssetPaths.ChargeHunter1Sfx,
                    SilksongAssetPaths.ChargeHunter2Sfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("charge_hunter_burst_vfx", 1f / 20f);
                break;
            case SilksongMod.Cards.HornetReaperChargeSlash:
                PreloadCrestSlash(
                    "charge_reaper_slash",
                    "charge_reaper_vfx",
                    0.075f,
                    SilksongAssetPaths.ChargeReaperSfx);
                break;
            case SilksongMod.Cards.HornetWandererChargeSlash:
                PreloadCrestSlash(
                    "charge_wanderer_slash",
                    "charge_wanderer_vfx",
                    0.055f,
                    SilksongAssetPaths.ChargeWandererSfx);
                break;
            case SilksongMod.Cards.HornetBeastChargeSlash:
                PreloadCrestSlash(
                    "charge_beast_slash",
                    "charge_beast_vfx",
                    0.042f,
                    SilksongAssetPaths.ChargeBeastSfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("charge_beast_rage_vfx", 0.042f);
                break;
            case SilksongMod.Cards.HornetWitchChargeSlash:
                PreloadCrestSlash(
                    "charge_witch_slash",
                    "charge_witch_vfx",
                    0.065f,
                    SilksongAssetPaths.ChargeWitchSfx);
                GetOrLoadBodyFrames("charge_witch_loop");
                break;
            case SilksongMod.Cards.HornetArchitectChargeSlash:
                PreloadCrestSlash(
                    "charge_architect_slash",
                    "charge_architect_vfx",
                    0.060f,
                    SilksongAssetPaths.ChargeArchitectSfx);
                break;
            case SilksongMod.Cards.HornetShamanChargeSlash:
                PreloadCrestSlash(
                    "charge_shaman_slash",
                    "charge_shaman_disc_vfx",
                    1f / 30f,
                    SilksongAssetPaths.ChargeShamanSfx,
                    SilksongAssetPaths.ChargeShamanImpactSfx);
                break;
            case SilksongMod.Cards.HornetSeafarerChargeSlash:
                PreloadCrestSlash(
                    "charge_seafarer_slash",
                    "charge_seafarer_vfx",
                    0.075f,
                    SilksongAssetPaths.ChargeSeafarerSfx);
                break;
            // 旧版 9 帧 hunter_attack：飞针冲刺等非纹章攻击仍沿用。
            case SilksongMod.Cards.HornetSwiftNeedleDash:
                GetOrLoadBodyFrames("hunter_attack");
                GetOrLoadVfxFrames("hunter_attack_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterAttackSfx);
                break;
            // ---- Phase 6 通用攻击牌扩容与三 Boss 技能动作/音效预热 ----
            case SilksongMod.Cards.HornetUpSlash:
                GetOrLoadBodyFrames("up_slash");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrestHunterSlashSfx);
                break;
            case SilksongMod.Cards.HornetDownSlash:
                GetOrLoadBodyFrames("hunter_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrestHunterSlashSfx);
                break;
            case SilksongMod.Cards.HornetChallenge:
                GetOrLoadBodyFrames("challenge_taunt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ChallengeGaramaSfx);
                break;
            case SilksongMod.Cards.HornetCancelRecovery:
            case SilksongMod.Cards.HornetSnitchPick:
                GetOrLoadBodyFrames("hunter_attack");
                GetOrLoadVfxFrames("hunter_attack_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterAttackSfx);
                break;
            case SilksongMod.Cards.HornetPollenShriek:
                GetOrLoadBodyFrames("challenge_taunt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PollenShriekScreamSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PollenShriekAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PollenShriekExplodeSfx);
                break;
            case SilksongMod.Cards.HornetCoralImpact:
                GetOrLoadBodyFrames("hunter_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearEnter1Sfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearEnter2Sfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearDestroySfx);
                break;
            case SilksongMod.Cards.HornetBladeDive:
                GetOrLoadBodyFrames("hunter_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaJumpSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaSpinSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaSpinLandSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaSpikesSfx);
                break;
            case SilksongMod.Cards.HornetDefend:
            case SilksongMod.Cards.HornetSwiftStep:
            case SilksongMod.Cards.HornetSpiderClimb:
                GetOrLoadBodyFrames("hornet_defend");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetDefendSfx);
                break;
            case SilksongMod.Cards.HornetWitchBind:
                // 女巫缚丝使用专属 bind_charge_witch 与漆黑藤蔓触须，不加载通用 hunter_bind 白丝；
                // 专属素材由 PreloadForPlayerDeck 在玩家持有女巫纹章时统一预热。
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
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            case SilksongMod.Cards.HornetSilkStorm:
                GetOrLoadBodyFrames("silk_storm_antic");
                GetOrLoadBodyFrames("silk_storm_attack");
                GetOrLoadBodyFrames("silk_storm_end");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkStormSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltStormSfx);
                break;
            case SilksongMod.Cards.HornetSilkSpear:
                GetOrLoadBodyFrames("silk_spear_antic");
                GetOrLoadBodyFrames("silk_spear_throwing");
                GetOrLoadBodyFrames("silk_spear_catch");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearCatchSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            case SilksongMod.Cards.HornetCrossStitch:
                GetOrLoadBodyFrames("cross_stitch_stance");
                GetOrLoadBodyFrames("cross_stitch_clash");
                GetOrLoadBodyFrames("cross_stitch_skid");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchPrepareSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchParrySfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchSlashSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            case SilksongMod.Cards.HornetRuneRage:
                GetOrLoadBodyFrames("rune_rage");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.RuneRageSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltRuneSfx);
                break;
            case SilksongMod.Cards.HornetPaleNails:
                GetOrLoadBodyFrames("pale_nails");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsShootSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(0));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(1));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(2));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            // ---- Phase 4A 蓝色工具：轻预热对应原版音效 ----
            case SilksongMod.Cards.HornetVoltFilament:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltStormSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltRuneSfx);
                break;
            case SilksongMod.Cards.HornetWardingBell:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWardingBellSfx);
                break;
            case SilksongMod.Cards.HornetSawtoothCirclet:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogworkSawSfx);
                break;
            case SilksongMod.Cards.HornetInjectorBand:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolInjectorBandSfx);
                break;
            // ---- Phase 4B 蓝色工具：轻预热对应原版音效 ----
            case SilksongMod.Cards.HornetClawMirror:
            case SilksongMod.Cards.HornetTwinClawMirror:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolDazzleBindSfx);
                break;
            case SilksongMod.Cards.HornetWispfireLantern:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWispShootSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWispExplodeSfx);
                break;
            // ---- Phase 4C 蓝色工具：储备缚丝免费发动当前纹章缚丝，需预热缚丝动作/特效/音效 ----
            case SilksongMod.Cards.HornetReserveBind:
                GetOrLoadBodyFrames("hunter_bind");
                GetOrLoadVfxFrames("hunter_bind_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterBindSfx);
                break;
            // ---- Phase 3A 红色工具：常规投掷交替播放 ToolThrow Q / ToolThrowAlt Q（40 FPS 8 帧），两套本体帧均需预热 ----
            case SilksongMod.Cards.HornetStraightPin:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolStraightPinSfx);
                break;
            case SilksongMod.Cards.HornetThreefoldPin:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolTripinSfx);
                break;
            case SilksongMod.Cards.HornetStingShard:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolBarbThrowSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolBarbBurstSfx);
                break;
            case SilksongMod.Cards.HornetTacks:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolTackLandSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolTackHitSfx);
                break;
            case SilksongMod.Cards.HornetLongpin:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolLongpinSfx);
                break;
            case SilksongMod.Cards.HornetLinecaster:
                GetOrLoadBodyFrames("linecaster_throw");
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishingThrowSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishingCatchSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishTossSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishSplatSfx);
                break;
            case SilksongMod.Cards.HornetFishTokenCard:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishTossSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishSplatSfx);
                break;
            case SilksongMod.Cards.HornetCurveclaw:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCurveclawSfx);
                break;
            case SilksongMod.Cards.HornetCurvesickle:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCurvesickleSfx);
                break;
            // ---- Phase 3B 红色工具：本体动作按源码拆分为 tool_throw_alt / webshot_fire_weaver / webshot_fire_quick ----
            case SilksongMod.Cards.HornetShakraRing:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolShakraRingSfx);
                break;
            case SilksongMod.Cards.HornetPimpilo:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolPimpiloExplodeSfx);
                break;
            case SilksongMod.Cards.HornetDustpilo:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolSaltBurstSfx);
                break;
            case SilksongMod.Cards.HornetConchDrill:
                GetOrLoadBodyFrames("tool_throw_alt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolConchDrillSfx);
                break;
            case SilksongMod.Cards.HornetCogworkSaw:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogworkSawSfx);
                break;
            case SilksongMod.Cards.HornetWebShotWeaver:
                GetOrLoadBodyFrames("webshot_fire_weaver");
                GetOrLoadBodyFrames("webshot_antic_gun_weaver");
                GetOrLoadBodyFrames("webshot_muzzle_weaver");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotWeaverAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotFireSfx);
                break;
            case SilksongMod.Cards.HornetWebShotForge:
                GetOrLoadBodyFrames("webshot_fire_quick");
                GetOrLoadBodyFrames("webshot_muzzle_forge");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotFireSfx);
                break;
            case SilksongMod.Cards.HornetWebShotArchitect:
                GetOrLoadBodyFrames("webshot_fire_quick");
                GetOrLoadBodyFrames("webshot_muzzle_architect");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotFireSfx);
                break;
            // ---- Phase 3C 红色工具（最后 8 张）：《丝之歌》原版专属本体动作 / 随从帧 / 专属音效轻预热 ----
            case SilksongMod.Cards.HornetDelversDrill:
                GetOrLoadBodyFrames("screw_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolDelversDrillSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolDelversDrillLoopSfx);
                break;
            case SilksongMod.Cards.HornetCogworkFlier:
                GetOrLoadBodyFrames("tool_throw_alt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogflySummonSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogflyDashSfx);
                SilksongMod.Mechanics.HornetCogflyManager.PreloadAssets();
                break;
            case SilksongMod.Cards.HornetVoltvessel:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltvesselAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltvesselSfx);
                break;
            case SilksongMod.Cards.HornetRosaryCannon:
                GetOrLoadBodyFrames("rosary_cannon_charge");
                GetOrLoadBodyFrames("rosary_cannon_shoot");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolRosaryCannonSfx);
                break;
            case SilksongMod.Cards.HornetFlintslate:
                GetOrLoadBodyFrames("flint_strike");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolFlintslateAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolFlintslateSfx);
                break;
            case SilksongMod.Cards.HornetSnareSetter:
                GetOrLoadBodyFrames("snare_set");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolSnareSetSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolSnareBurstSfx);
                break;
            case SilksongMod.Cards.HornetFleaBrew:
                GetOrLoadBodyFrames("flea_brew");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolFleaBrewSfx);
                break;
            case SilksongMod.Cards.HornetPlasmiumPhial:
                GetOrLoadBodyFrames("syringe_inject");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolPlasmiumInjectSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolPlasmiumRegenSfx);
                break;
        }

        SilksongMod.Vfx.HornetCombatVfx.PreloadForCard(card);
    }

    /// <summary>轻预热单个纹章挥砍动作本体帧、敌人刀光 VFX（默认每帧 0.075s）与对应挥砍音效。</summary>
    private static void PreloadCrestSlash(string animName, string? vfxName, params string?[] sfxPaths)
    {
        PreloadCrestSlash(animName, vfxName, 0.075f, sfxPaths);
    }

    /// <summary>轻预热单个纹章动作本体帧、敌人特效序列帧（按指定每帧停留时长缓存）与对应音效。</summary>
    private static void PreloadCrestSlash(string animName, string? vfxName, float vfxFrameDuration, params string?[] sfxPaths)
    {
        GetOrLoadBodyFrames(animName);
        if (!string.IsNullOrWhiteSpace(vfxName))
        {
            SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx(vfxName, vfxFrameDuration);
        }

        foreach (string? sfxPath in sfxPaths)
        {
            HornetCombatAudio.PreloadSfx(sfxPath);
        }
    }

    /// <summary>常规投掷工具交替使用 ToolThrow Q / ToolThrowAlt Q，两套 8 帧本体动作一并预热。</summary>
    private static void PreloadToolThrowPair()
    {
        GetOrLoadBodyFrames("tool_throw");
        GetOrLoadBodyFrames("tool_throw_alt");
    }

    /// <summary>释放静态动作帧缓存强引用（战斗结束与退出时调用，配合 CacheMode.Reuse 避免纹理 RID 泄漏）。</summary>
    public static void ReleaseCachedAssets()
    {
        SharedBodyFrameCache.Clear();
        SharedVfxFrameCache.Clear();
        SharedDeathVfxTextureCache.Clear();
        SharedDeathAtlasFrameCache.Clear();
        SharedDeathTextureAdditiveCache.Clear();
        SharedDeathAddMaterialCache.Clear();
        _deathSilkScrollShader = null;
        _deathWebMistShader = null;
        _deathBlackDotTexture = null;
        _lastHurtSfxPlayTicksMs = 0;
        SilksongMod.Mechanics.HornetCogflyManager.ReleaseCachedAssets();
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

    /// <summary>
    /// 便捷入口：在复活或新战斗开始时强制清理指定生物的死亡演出状态并恢复 Idle / 可见 / 坐标归位。
    /// 供战斗起止钩子与复活补丁调用（节点不存在时静默跳过）。
    /// </summary>
    public static void TryCancelDeathForCreature(Creature? creature)
    {
        if (creature == null || creature.IsDead)
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.CancelDeathAndRestoreIdle();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 清理大黄蜂死亡演出状态失败（已忽略）: {ex.Message}");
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

    /// <summary>
    /// 纯表现层：设置 %Visuals 整体透明度（潜伏虚空半透明 / 恢复实体）。
    /// <paramref name="duration"/> &lt;= 0 立即生效；&gt; 0 时平滑过渡。仅影响表现层，不触碰本体逻辑坐标与伤害。
    /// </summary>
    public void SetVisualAlpha(float alpha, float duration = 0f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualAlphaTween();
        float clamped = Mathf.Clamp(alpha, 0f, 1f);
        Color current = visuals.Modulate;
        Color target = new(current.R, current.G, current.B, clamped);
        if (duration <= 0f || !IsInsideTree())
        {
            visuals.Modulate = target;
            return;
        }

        _visualAlphaTween = visuals.CreateTween();
        _visualAlphaTween.TweenProperty(visuals, "modulate", target, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void KillVisualAlphaTween()
    {
        try
        {
            _visualAlphaTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _visualAlphaTween = null;
    }

    /// <summary>
    /// 【深潜突袭】Phase 1：让大黄蜂本体真正沉入深渊黑池——
    /// %Visuals 向下位移 <paramref name="sinkY"/>、Scale.Y 压扁至 0.15、Modulate.A 归 0，耗时 <paramref name="duration"/>；
    /// 沉没完成后隐藏 %Visuals，确保整个敌方回合完全不可见。
    /// </summary>
    public void PlayAbyssalSubmerge(float duration = 0.22f, float sinkY = 70f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        if (!_hasAbyssalBaseline)
        {
            _abyssalBaselinePosition = visuals.Position;
            _abyssalBaselineScale = visuals.Scale;
            _abyssalBaselineModulate = visuals.Modulate;
            _hasAbyssalBaseline = true;
        }

        float safeDuration = Mathf.Max(0.05f, duration);
        Vector2 targetPosition = _abyssalBaselinePosition + new Vector2(0f, sinkY);
        Vector2 targetScale = new Vector2(_abyssalBaselineScale.X, _abyssalBaselineScale.Y * 0.15f);
        Color targetModulate = new(
            _abyssalBaselineModulate.R,
            _abyssalBaselineModulate.G,
            _abyssalBaselineModulate.B,
            0f);
        visuals.Visible = true;
        if (!IsInsideTree() || safeDuration <= 0.001f)
        {
            visuals.Position = targetPosition;
            visuals.Scale = targetScale;
            visuals.Modulate = targetModulate;
            visuals.Visible = false;
            return;
        }

        _abyssalTween = visuals.CreateTween();
        _abyssalTween.SetParallel(true);
        _abyssalTween.TweenProperty(visuals, "position", targetPosition, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _abyssalTween.TweenProperty(visuals, "scale", targetScale, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _abyssalTween.TweenProperty(visuals, "modulate", targetModulate, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _abyssalTween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(visuals) && !visuals.IsQueuedForDeletion() && _hasAbyssalBaseline)
            {
                visuals.Position = _abyssalBaselinePosition + new Vector2(0f, sinkY);
                visuals.Scale = new Vector2(_abyssalBaselineScale.X, _abyssalBaselineScale.Y * 0.15f);
                visuals.Modulate = new Color(
                    _abyssalBaselineModulate.R,
                    _abyssalBaselineModulate.G,
                    _abyssalBaselineModulate.B,
                    0f);
                visuals.Visible = false;
            }
        };
    }

    /// <summary>
    /// 【深潜突袭】Phase 3：大黄蜂从地下 Y+70 弹射回原位，恢复原 Scale 与 Modulate.A = 1，耗时 <paramref name="duration"/>。
    /// </summary>
    public void PlayAbyssalEmerge(float duration = 0.18f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            ClearAbyssalBaseline();
            return;
        }

        KillVisualMoveTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        Vector2 restorePosition = _hasAbyssalBaseline ? _abyssalBaselinePosition : Vector2.Zero;
        Vector2 restoreScale = _hasAbyssalBaseline ? _abyssalBaselineScale : Vector2.One;
        Color restoreModulate = _hasAbyssalBaseline ? _abyssalBaselineModulate : Colors.White;
        restoreModulate = new Color(restoreModulate.R, restoreModulate.G, restoreModulate.B, 1f);
        float safeDuration = Mathf.Max(0.05f, duration);

        visuals.Visible = true;
        // 若此前处于沉没态，确保从地下起点开始弹射。
        if (_hasAbyssalBaseline)
        {
            visuals.Position = restorePosition + new Vector2(0f, 70f);
            visuals.Scale = new Vector2(restoreScale.X, restoreScale.Y * 0.15f);
            visuals.Modulate = new Color(restoreModulate.R, restoreModulate.G, restoreModulate.B, 0f);
        }

        if (!IsInsideTree() || safeDuration <= 0.001f)
        {
            visuals.Position = restorePosition;
            visuals.Scale = restoreScale;
            visuals.Modulate = restoreModulate;
            visuals.Visible = true;
            ClearAbyssalBaseline();
            return;
        }

        _abyssalTween = visuals.CreateTween();
        _abyssalTween.SetParallel(true);
        _abyssalTween.TweenProperty(visuals, "position", restorePosition, safeDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _abyssalTween.TweenProperty(visuals, "scale", restoreScale, safeDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _abyssalTween.TweenProperty(visuals, "modulate", restoreModulate, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _abyssalTween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(visuals) && !visuals.IsQueuedForDeletion())
            {
                visuals.Position = restorePosition;
                visuals.Scale = restoreScale;
                visuals.Modulate = restoreModulate;
                visuals.Visible = true;
            }

            ClearAbyssalBaseline();
        };
    }

    /// <summary>
    /// 无条件立即恢复 %Visuals 的 Position / Scale / Modulate.A = 1 与 Visible = true，并清理深渊 Tween。
    /// 用于下回合兜底、死亡、Power 被移除与战斗结束，绝不留下隐身或错位。
    /// </summary>
    public void RestoreAbyssalImmediate()
    {
        KillVisualMoveTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            Vector2 restorePosition = _hasAbyssalBaseline ? _abyssalBaselinePosition : Vector2.Zero;
            Vector2 restoreScale = _hasAbyssalBaseline ? _abyssalBaselineScale : Vector2.One;
            Color restoreModulate = _hasAbyssalBaseline ? _abyssalBaselineModulate : Colors.White;
            visuals.Position = restorePosition;
            visuals.Scale = restoreScale;
            visuals.Modulate = new Color(restoreModulate.R, restoreModulate.G, restoreModulate.B, 1f);
            visuals.Visible = true;
        }

        ClearAbyssalBaseline();
    }

    private void ClearAbyssalBaseline()
    {
        _hasAbyssalBaseline = false;
        _abyssalBaselinePosition = Vector2.Zero;
        _abyssalBaselineScale = Vector2.One;
        _abyssalBaselineModulate = Colors.White;
    }

    private void KillAbyssalTween()
    {
        try
        {
            _abyssalTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _abyssalTween = null;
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

        return CheckPathExistsCached(GetBodyFramePath(animName, 0));
    }

    /// <summary>按动作名解析本体序列帧路径（女巫缚丝蓄力使用 characters/hornet/bind_charge_witch/000.png 约定，其余沿用 combat 序列帧）。</summary>
    private static string GetBodyFramePath(string animName, int frameIndex)
    {
        return string.Equals(animName, BindChargeWitchAnimName, StringComparison.Ordinal)
            ? SilksongAssetPaths.HornetBindChargeWitchFrame(frameIndex)
            : SilksongAssetPaths.HornetCombatAnimFrame(animName, frameIndex);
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
        float sfxGainOffsetDb = 0f,
        float? vfxFps = null)
    {
        if (creature != null)
        {
            try
            {
                NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
                if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                    && GodotObject.IsInstanceValid(visuals))
                {
                    visuals.PlayCombatAction(animName, vfxName, fps, loop, vfxFps);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[SilksongMod] 播放大黄蜂战斗动作失败（已忽略） {animName}: {ex.Message}");
            }
        }

        if (!string.IsNullOrEmpty(sfxPath))
        {
            // 受击音效 80ms 轻量节流：多段攻击连续掉血时允许受击动作重播，但不叠加同音效防破音。
            if (string.Equals(sfxPath, SilksongAssetPaths.HornetHurtSfx, StringComparison.Ordinal)
                && !TryReserveHurtSfxWindow())
            {
                return;
            }

            HornetCombatAudio.PlaySfxIfExists(sfxPath, sfxGainOffsetDb);
        }
    }

    private static bool TryReserveHurtSfxWindow()
    {
        ulong now = Time.GetTicksMsec();
        if (_lastHurtSfxPlayTicksMs != 0
            && now - _lastHurtSfxPlayTicksMs < HurtSfxThrottleIntervalMs)
        {
            return false;
        }

        _lastHurtSfxPlayTicksMs = now;
        return true;
    }

    /// <summary>
    /// 运行时动态播放战斗动作与可选刀光特效：
    /// 首次播放 animName 时扫描 .../creature_visuals/hornet/{animName}/{animName}_00.png（递增直到不存在），
    /// 找到帧则动态注册到本体 SpriteFrames 并播放，播完通过 AnimationFinished 切回 "Idle"（loop=false 时）；
    /// 找不到帧则静默保持 "Idle"。vfxName 同理扫描 .../vfx/characters/hornet/{vfxName}/ 并在 %WeaponVfx 同步播放，
    /// 播完隐藏，不存在则不显示。
    /// </summary>
    public void PlayCombatAction(
        string animName,
        string? vfxName = null,
        float fps = 12f,
        bool loop = false,
        float? vfxFps = null)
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
            PlayVfxAction(vfxName, vfxFps ?? fps);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂刀光特效失败（已忽略） {vfxName}: {ex.Message}");
        }
    }

    /// <summary>
    /// 便捷入口：同时播放本体动作与以 creature_visuals 同画布序列帧为底的 WeaponVfx 枪身/枪口层。
    /// 例如 webshot_fire_weaver 本体 15 FPS + webshot_antic_gun_weaver 枪身 16 FPS，
    /// 两者同在 %SpriteRoot 下共用 position/scale，实现与本体 100% 像素锁定。
    /// </summary>
    public static void TryPlayForCreatureWithWeaponVfx(
        Creature? creature,
        string animName,
        float fps,
        string? weaponAnimName,
        float weaponFps)
    {
        if (creature == null)
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.PlayBodyWithWeaponLayer(animName, fps, weaponAnimName, weaponFps);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体+枪身层失败（已忽略） {animName}/{weaponAnimName}: {ex.Message}");
        }
    }

    /// <summary>仅切换 WeaponVfx 枪身/枪口层（不重播本体动作），供丝弹开火瞬间从蓄力枪身切到枪口光效。</summary>
    public static void TryPlayWeaponVfxForCreature(Creature? creature, string? weaponAnimName, float fps)
    {
        if (creature == null || string.IsNullOrWhiteSpace(weaponAnimName))
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.PlayWeaponLayerFromBodyFrames(weaponAnimName, fps);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂枪身层失败（已忽略） {weaponAnimName}: {ex.Message}");
        }
    }

    /// <summary>实例入口：播放本体动作 + 同画布 WeaponVfx 枪身层。</summary>
    public void PlayBodyWithWeaponLayer(string animName, float fps, string? weaponAnimName, float weaponFps)
    {
        try
        {
            PlayBodyAction(animName, fps, loop: false);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体动作失败（已忽略） {animName}: {ex.Message}");
        }

        PlayWeaponLayerFromBodyFrames(weaponAnimName, weaponFps);
    }

    /// <summary>实例入口：仅播放 WeaponVfx 枪身/枪口层（从 creature_visuals 同画布帧目录加载）。</summary>
    public void PlayWeaponLayerFromBodyFrames(string? weaponAnimName, float fps)
    {
        try
        {
            PlayVfxAction(weaponAnimName, fps, fromCreatureVisuals: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂枪身特效失败（已忽略） {weaponAnimName}: {ex.Message}");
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

    private void PlayVfxAction(string? vfxName, float fps, bool fromCreatureVisuals = false)
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx == null || !GodotObject.IsInstanceValid(vfx))
        {
            return;
        }

        bool hasFrames = !string.IsNullOrWhiteSpace(vfxName)
            && (fromCreatureVisuals ? HasBodyFrames(vfxName!) : HasVfxFrames(vfxName!));
        if (!hasFrames)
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

        string resolvedVfxName = vfxName!;
        StringName vfxKey = new(resolvedVfxName);
        if (!frames.HasAnimation(vfxKey))
        {
            List<Texture2D> textures = fromCreatureVisuals
                ? GetOrLoadBodyFrames(resolvedVfxName)
                : GetOrLoadVfxFrames(resolvedVfxName);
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

    /// <summary>
    /// 完整还原《丝之歌》原版死亡演出（T=0 触发，纯表现层，不触碰任何战斗/联机状态）：
    /// 1. T=0：中断受击/动作动画，播放 hornet_death.wav（-3 dB）+ 轮播 1 条 Death Hornet Voice（-4 dB）；
    ///    本体播放 Death（16 帧 @12 FPS ≈1.33s）并叠加确定性高频颤抖（±3→5 px 逐渐增强）；
    /// 2. T=0.40s～2.18s：原版 Pt Strands（68 条丝粒分批覆盖）+ 26 条 death_silk_hair 弧形滚动白丝 +
    ///    双层极坐标丝雾持续翻涌；
    /// 3. T=1.33s：Death 首遍播完 → 动态注册的 death_struggle（帧 5..8 循环 @12 FPS）无缝挣扎至 T=2.25s；
    /// 4. T=2.25s（原版 FSM Start 0.40s + Blow 1.85s，精准踩中 hornet_death.wav 爆裂轰鸣）：
    ///    切入 Death_Final（3 帧 @12 FPS = 0.25s）+ 冲天纯白 Death Flash 光柱；
    /// 5. T=2.50s：本体淡出、丝束与丝雾向外干脆淡出、纯白丝茧凝聚显形并常驻悬停；
    ///    单人死亡结算延后至 3.60s 后弹出（完整听完 3.44s 音轨）；
    /// 6. 同一场死亡防重入（_deathSequenceActive 守卫，直到破茧复活 / 战斗结束复位）。
    /// </summary>
    public void StartDeathSequence()
    {
        if (_deathSequenceActive)
        {
            return;
        }

        Log.Info("[SilksongMod] 触发大黄蜂死亡演出 (Death -> Death_Final -> Strands -> Cocoon)");
        KillDeathTweens();
        CleanupDeathContainers();
        _deathSequenceActive = true;
        _deathFinalStarted = false;
        _deathBurstTriggered = false;
        _deathBodyFaded = false;
        _deathCocoonShown = false;
        _reviveSequenceActive = false;

        CreateDeathContainers();

        // 立即中断受击/位移/潜伏等既有演出，清理本体染色与独立武器特效层，确保本体重新可见。
        RestoreAbyssalImmediate();
        ResetVisualPositionImmediate();
        SetVisualBodyVisible(true);
        KillBodyFlashTween();
        AnimatedSprite2D? body = BodySprite;
        if (body != null && GodotObject.IsInstanceValid(body))
        {
            body.Modulate = Colors.White;
            body.Visible = true;
        }

        AnimatedSprite2D? weaponVfx = WeaponVfx;
        if (weaponVfx != null && GodotObject.IsInstanceValid(weaponVfx))
        {
            weaponVfx.Stop();
            weaponVfx.Visible = false;
        }

        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Position = Vector2.Zero;
            Color modulate = visuals.Modulate;
            visuals.Modulate = new Color(modulate.R, modulate.G, modulate.B, 1f);
            visuals.Visible = true;
            _deathBaseVisualPosition = visuals.Position;
            _deathBaseVisualScale = visuals.Scale;
        }
        else
        {
            _deathBaseVisualPosition = Vector2.Zero;
            _deathBaseVisualScale = Vector2.One;
        }

        // 先启动本体 Death（同时把 "death" 序列帧动态注册进 SpriteFrames，供随后 RitsuLib Dead 触发器直接复用）。
        PlayBodyAction(DeathAnimName, DeathAnimFps, loop: false);

        PlayDeathAudio();

        // 原版 Hornet Death Effect Lines playOnAwake=true：T=0 受死瞬间立刻发射初爆丝光射线 + 16 颗黑点碎粒。
        SpawnDeathEffectLinesRound();
        SpawnDeathBlackDots();

        if (visuals != null && GodotObject.IsInstanceValid(visuals) && IsInsideTree())
        {
            // 颤抖覆盖 Death + Death_Final，爆裂前达到 ±5px 峰值。
            _deathJitterTween = CreateTween();
            _deathJitterTween.TweenMethod(Callable.From<float>(ApplyDeathJitter), 0f, 1f, DeathTremorDuration)
                .SetTrans(Tween.TransitionType.Linear);

            // T≈1.33s：Death 首遍播完 → 无缝切入 death_struggle（帧 5..8 循环）挣扎至 T=2.25s。
            _deathPhaseOneTween = CreateTween();
            _deathPhaseOneTween.TweenInterval(DeathSequenceDuration);
            _deathPhaseOneTween.TweenCallback(Callable.From(BeginDeathStruggleLoop));

            // T=2.25s：原版 Explode 爆裂节点 → Death_Final + 冲天 Death Flash 光柱（精准踩中 hornet_death.wav 高潮）。
            _deathExplodeTween = CreateTween();
            _deathExplodeTween.TweenInterval(DeathExplodeDelay);
            _deathExplodeTween.TweenCallback(Callable.From(OnDeathPhaseOneFinished));

            // T=0.40s：原版 Blow 起点，Pt Strands + Strands 滚动丝流溢出。
            _deathStrandsStartTween = CreateTween();
            _deathStrandsStartTween.TweenInterval(DeathStrandsStartDelay);
            _deathStrandsStartTween.TweenCallback(Callable.From(SpawnDeathStrandsVfx));

            // T=0.40s：原版 Hero Death Mist Effect 丝雾同步淡入。
            _deathMistSpawnTween = CreateTween();
            _deathMistSpawnTween.TweenInterval(DeathMistStartDelay);
            _deathMistSpawnTween.TweenCallback(Callable.From(SpawnDeathMist));
        }
        else
        {
            SpawnDeathMist();
            SpawnDeathStrandsVfx();
            BeginDeathStruggleLoop();
            OnDeathPhaseOneFinished();
        }
    }

    /// <summary>死亡音效双层叠加：主音效 + 确定性轮播 1 条死亡人声（不使用任何随机数）。</summary>
    private void PlayDeathAudio()
    {
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.HornetDeathSfx, DeathMainSfxGainOffsetDb);

        string[] voicePaths = SilksongAssetPaths.HornetDeathVoiceSfxPaths;
        if (voicePaths.Length == 0)
        {
            return;
        }

        int index = _nextDeathVoiceIndex % voicePaths.Length;
        if (index < 0)
        {
            index = 0;
        }

        _nextDeathVoiceIndex = (index + 1) % voicePaths.Length;
        string voicePath = voicePaths[index];
        if (!string.IsNullOrEmpty(voicePath))
        {
            HornetCombatAudio.PlaySfxIfExists(voicePath, DeathVoiceSfxGainOffsetDb);
        }
    }

    /// <summary>死亡蓄爆阶段确定性高频颤抖：幅度随进度由 ±3 px 增至 ±5 px。</summary>
    private void ApplyDeathJitter(float progress)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        float clamped = Mathf.Clamp(progress, 0f, 1f);
        float amplitude = Mathf.Lerp(DeathJitterMinPx, DeathJitterMaxPx, clamped);
        float elapsed = clamped * DeathTremorDuration;
        float offsetX = Mathf.Sin(elapsed * Mathf.Tau * 24f) * amplitude;
        float offsetY = Mathf.Sin(elapsed * Mathf.Tau * 31f) * amplitude * 0.65f;
        visuals.Position = _deathBaseVisualPosition + new Vector2(offsetX, offsetY);
    }

    /// <summary>T≈1.33s：Death 首遍播完，转入由 death 帧 5..8 动态注册的 death_struggle 循环（12 FPS）挣扎至 T=2.25s。</summary>
    private void BeginDeathStruggleLoop()
    {
        if (!_deathSequenceActive || _deathFinalStarted)
        {
            return;
        }

        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        SpriteFrames? frames = body.SpriteFrames;
        if (frames == null)
        {
            return;
        }

        StringName key = new(DeathStruggleAnimName);
        if (!frames.HasAnimation(key))
        {
            List<Texture2D> deathFrames = GetOrLoadBodyFrames(DeathAnimName);
            if (deathFrames.Count <= 8)
            {
                return;
            }

            frames.AddAnimation(key);
            for (int frameIndex = 5; frameIndex <= 8; frameIndex++)
            {
                frames.AddFrame(key, deathFrames[frameIndex], 1.0f);
            }
        }

        frames.SetAnimationSpeed(key, DeathAnimFps);
        frames.SetAnimationLoop(key, true);
        if (!_bodyFinishedConnected)
        {
            body.AnimationFinished += OnBodyAnimationFinished;
            _bodyFinishedConnected = true;
        }

        body.Stop();
        body.Animation = key;
        body.Frame = 0;
        body.FrameProgress = 0f;
        body.Play(key);
    }

    private void OnDeathPhaseOneFinished()
    {
        if (!_deathSequenceActive || _deathFinalStarted)
        {
            return;
        }

        _deathFinalStarted = true;

        try
        {
            PlayBodyAction(DeathFinalAnimName, DeathFinalAnimFps, loop: false);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂 Death_Final 失败（已忽略）: {ex.Message}");
        }

        // T=1.33s：Death_Final 切入瞬间爆发原版 Death Flash（Attack Flash 4 帧 @18 FPS）；原版 Explode 没有第二轮辐射刺。
        if (_deathVfxRoot != null && GodotObject.IsInstanceValid(_deathVfxRoot))
        {
            SpawnDeathFlashBurst(_deathVfxRoot, 1.0f, 1f, zIndex: 5, upwardPillar: true);
        }

        if (IsInsideTree())
        {
            _deathFinalDelayTween = CreateTween();
            _deathFinalDelayTween.TweenInterval(DeathFinalDuration);
            _deathFinalDelayTween.TweenCallback(Callable.From(OnDeathFinalFinished));
        }
        else
        {
            OnDeathFinalFinished();
        }
    }

    /// <summary>T=2.50s（2.25s + Death_Final 0.25s）：本体淡出、丝束与丝雾向外干脆淡出、纯白丝茧显形。</summary>
    private void OnDeathFinalFinished()
    {
        if (!_deathSequenceActive || _deathBodyFaded)
        {
            return;
        }

        _deathBodyFaded = true;
        try
        {
            _deathJitterTween?.Kill();
        }
        catch (Exception)
        {
            // ignore
        }

        _deathJitterTween = null;
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Position = _deathBaseVisualPosition;
        }

        // T=1.58s：原版丝雾随化茧淡出。
        FadeOutDeathMist();

        try
        {
            DisperseDeathStrandsVfx();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 死亡丝束消散失败（已忽略）: {ex.Message}");
        }

        if (IsInsideTree())
        {
            _deathCocoonAppearTween = CreateTween();
            _deathCocoonAppearTween.TweenInterval(DeathCocoonAppearDelay);
            _deathCocoonAppearTween.TweenCallback(Callable.From(SpawnDeathCocoon));
        }
        else
        {
            SpawnDeathCocoon();
        }

        if (visuals != null && GodotObject.IsInstanceValid(visuals) && IsInsideTree())
        {
            _deathFadeTween = visuals.CreateTween();
            _deathFadeTween.TweenProperty(visuals, "modulate:a", 0f, DeathBodyFadeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _deathFadeTween.TweenCallback(Callable.From(OnDeathBodyFadeOutComplete));
        }
        else
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                Color modulate = visuals.Modulate;
                visuals.Modulate = new Color(modulate.R, modulate.G, modulate.B, 0f);
            }

            OnDeathBodyFadeOutComplete();
        }
    }

    private void OnDeathBodyFadeOutComplete()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        AnimatedSprite2D? body = BodySprite;
        if (body != null && GodotObject.IsInstanceValid(body))
        {
            body.Stop();
        }
    }

    private Vector2 ResolveDeathCenterLocal()
    {
        Node2D? centerMarker = GetNodeOrNull<Node2D>("%CenterPos");
        return centerMarker != null && GodotObject.IsInstanceValid(centerMarker)
            ? centerMarker.Position
            : DeathBurstCenterFallback;
    }

    /// <summary>创建独立死亡 VFX 容器与丝茧容器（均挂在大黄蜂视觉根节点下，不随本体 Modulate.A 淡出）。</summary>
    private void CreateDeathContainers()
    {
        Vector2 centerLocal = ResolveDeathCenterLocal();

        _deathVfxRoot = new Node2D
        {
            Name = "HornetDeathVfxRoot",
            Position = centerLocal,
            ZIndex = 20
        };
        AddChild(_deathVfxRoot);

        _deathCocoonBasePosition = centerLocal;
        _deathCocoonRoot = new Node2D
        {
            Name = "HornetDeathCocoonRoot",
            Position = centerLocal,
            Scale = Vector2.One * DeathCocoonStartScale,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Visible = false,
            ZIndex = 18
        };
        AddChild(_deathCocoonRoot);
        _deathCocoonBackThread = null;
        _deathCocoonShell = null;
    }

    /// <summary>T=0.40s～2.18s：原版 Pt Strands 丝粒（68 条）+ Strands 滚动丝流（26 条 Shader 滚动白丝）溢出。</summary>
    private void SpawnDeathStrandsVfx()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        Node2D? vfxRoot = _deathVfxRoot;
        if (vfxRoot == null || !GodotObject.IsInstanceValid(vfxRoot))
        {
            return;
        }

        if (_deathStrandsRoot != null && GodotObject.IsInstanceValid(_deathStrandsRoot))
        {
            _deathStrandsRoot.QueueFree();
        }

        var strandsRoot = new Node2D
        {
            Name = "DeathStrands",
            Position = Vector2.Zero,
            ZIndex = 1
        };
        vfxRoot.AddChild(strandsRoot);
        _deathStrandsRoot = strandsRoot;

        // 1) 原版 Pt Strands：death_web_particle 1×4 竖排 4 帧精灵表（30 FPS），68 条细白丝粒分批覆盖 T=0.40~2.18s。
        List<Texture2D> webFrames = GetOrLoadDeathWebParticleFrames();
        Texture2D? webBase = GetOrLoadDeathWebParticleBaseTexture();
        CanvasItemMaterial? webMaterial = ResolveDeathMaterial(webBase, "death_web_particle");
        if (webFrames.Count > 0)
        {
            const string webKey = "pt_strands_web";
            SpriteFrames webSpriteFrames = new();
            webSpriteFrames.AddAnimation(webKey);
            foreach (Texture2D frameTexture in webFrames)
            {
                webSpriteFrames.AddFrame(new StringName(webKey), frameTexture, 1.0f);
            }

            webSpriteFrames.SetAnimationSpeed(new StringName(webKey), 30f);
            webSpriteFrames.SetAnimationLoop(new StringName(webKey), true);

            for (int i = 0; i < DeathPtStrandsCount; i++)
            {
                // 主向上半圆扇面 + 少量四周飘散，绝不集中扎向地下。
                float angle;
                if (i < 38)
                {
                    float t = (i + 0.5f) / 38f;
                    angle = Mathf.DegToRad(Mathf.Lerp(-174f, -6f, t)) + ((i % 5) - 2) * 0.025f;
                }
                else
                {
                    int j = i - 38;
                    angle = j * Mathf.Tau / 18f + 0.3f + ((j % 3) - 1) * 0.08f;
                }

                Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
                float distance = 220f + (i % 9) * 32f; // 220~476px
                float delay = (i % 34) * (1.78f / 33f); // T=0.40s 起分批均匀覆盖至 T≈2.18s
                float life = 0.52f + (i % 4) * 0.075f;
                float baseRotation = angle + ((i % 3) - 1) * 0.20f;
                float spin = ((i % 2 == 0) ? 1f : -1f) * (1.0f + (i % 4) * 0.30f);
                float scale = 0.52f + (i % 4) * 0.11f; // 0.52~0.85 小巧轻盈弯丝屑

                var ember = new AnimatedSprite2D
                {
                    Name = $"PtStrand{i}",
                    SpriteFrames = webSpriteFrames,
                    Animation = webKey,
                    Material = webMaterial,
                    Centered = true,
                    Position = Vector2.Zero,
                    Rotation = baseRotation,
                    Scale = Vector2.One * scale,
                    Modulate = new Color(1f, 1f, 1f, 0f),
                    ZIndex = 2
                };
                strandsRoot.AddChild(ember);
                ember.Play(new StringName(webKey));
                ember.Frame = i % Mathf.Max(1, webFrames.Count);
                ember.FrameProgress = 0f;

                Tween? emberTween = ember.CreateTween();
                emberTween.SetParallel(true);
                emberTween.TweenProperty(ember, "position", direction * distance, life)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                emberTween.TweenProperty(ember, "rotation", baseRotation + spin * life, life)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Linear);
                emberTween.TweenProperty(ember, "modulate:a", 0.95f, 0.08f)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);

                Tween? emberFade = ember.CreateTween();
                emberFade.TweenInterval(delay + Mathf.Max(0.12f, life - 0.22f));
                emberFade.TweenProperty(ember, "modulate:a", 0f, 0.22f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                emberFade.TweenCallback(Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(ember))
                    {
                        ember.QueueFree();
                    }
                }));
            }
        }

        // 2) 原版 Strands：death_silk_hair 256×512 + 纯代码弯曲滚动 Shader（真正的向外喷射 + 微弯长弧 + 正确首尾淡出），
        //    26 条白丝（22 条上半圆 -176°~-4° + 4 条贴地/侧下 166°/155°/14°/25°），
        //    Offset=(0,-256) 让贴图底端锚定身体中心，T=0.20s 起分批向上/四周抽出。
        Texture2D? hairTexture = GetOrLoadDeathSilkHairTexture();
        Shader? scrollShader = GetOrCreateDeathSilkScrollShader();
        if (hairTexture != null && scrollShader != null)
        {
            for (int i = 0; i < DeathSilkHairCount; i++)
            {
                float angleDeg;
                if (i < 22)
                {
                    float t = (i + 0.5f) / 22f;
                    angleDeg = Mathf.Lerp(-176f, -4f, t) + (((i * 3) % 5) - 2) * 0.6f;
                }
                else
                {
                    angleDeg = (i - 22) switch
                    {
                        0 => 166f,
                        1 => 155f,
                        2 => 14f,
                        _ => 25f,
                    };
                }

                float angle = Mathf.DegToRad(angleDeg);
                float targetLengthPx = 480f + (i % 8) * 58f; // 480~886px
                float widthScale = 0.22f + (i % 5) * 0.055f; // 0.22~0.44 清晰锋利
                float lengthScale = targetLengthPx / 512f;
                float curveStrength = ((i % 7) - 3) * 0.08f; // -0.24~+0.24 优雅弯曲
                float scrollSpeed = 2.0f + ((i * 7) % 8) * 0.14f; // 2.0~2.98 向外抽射
                float phaseOffset = ((i * 37) % 100) / 100f;
                float delay = (i % 7) * 0.028f;

                var scrollMaterial = new ShaderMaterial
                {
                    Shader = scrollShader
                };
                scrollMaterial.SetShaderParameter("scroll_speed", scrollSpeed);
                scrollMaterial.SetShaderParameter("phase_offset", phaseOffset);
                scrollMaterial.SetShaderParameter("curve_strength", curveStrength);

                var strand = new Sprite2D
                {
                    Name = $"SilkStrand{i}",
                    Texture = hairTexture,
                    Material = scrollMaterial,
                    Centered = true,
                    Position = Vector2.Zero,
                    Offset = new Vector2(0f, -256f), // 贴图底端锚定身体中心，避免悬空
                    Rotation = angle + (Mathf.Pi / 2f),
                    Scale = new Vector2(widthScale, lengthScale * 0.04f),
                    Modulate = new Color(1f, 1f, 1f, 0f),
                    ZIndex = 0
                };
                strandsRoot.AddChild(strand);

                Tween? strandTween = strand.CreateTween();
                strandTween.SetParallel(true);
                strandTween.TweenProperty(strand, "scale", new Vector2(widthScale, lengthScale), 0.26f)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.Out);
                strandTween.TweenProperty(strand, "modulate:a", DeathStrandsMaxAlpha, 0.15f)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
            }
        }

        Log.Info($"[SilksongMod] 死亡吐丝触发: web_frames={webFrames.Count}, silk_hair={hairTexture != null}, pt_strands={DeathPtStrandsCount}, scroll_strands={DeathSilkHairCount}");
    }

    /// <summary>T=0.30s：原版 Hero Death Mist Effect 双层反向旋转苍白丝雾拱幕（960px/0.72 + 1160px/0.58，Mix）。</summary>
    private void SpawnDeathMist()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        Node2D? vfxRoot = _deathVfxRoot;
        if (vfxRoot == null || !GodotObject.IsInstanceValid(vfxRoot))
        {
            return;
        }

        foreach (Sprite2D oldMist in _deathMistSprites)
        {
            if (oldMist != null && GodotObject.IsInstanceValid(oldMist))
            {
                oldMist.QueueFree();
            }
        }

        _deathMistSprites.Clear();

        Texture2D? mistTexture = GetOrLoadDeathWebMistTexture();
        Shader? mistShader = GetOrCreateDeathWebMistShader();
        if (mistTexture == null || mistShader == null)
        {
            return;
        }

        (string Name, float Speed, float SizePx, float AngOffset, float PeakAlpha)[] layers =
        [
            ("HeroDeathMistEffect", DeathMistLayer1Speed, DeathMistLayer1SizePx, DeathMistLayer1AngOffset, DeathMistLayer1Alpha),
            ("HeroDeathMistEffect2", DeathMistLayer2Speed, DeathMistLayer2SizePx, DeathMistLayer2AngOffset, DeathMistLayer2Alpha),
        ];

        _deathMistStartTween = CreateTween();
        _deathMistStartTween.SetParallel(true);
        foreach ((string Name, float Speed, float SizePx, float AngOffset, float PeakAlpha) layer in layers)
        {
            float targetScale = layer.SizePx / Mathf.Max(1f, mistTexture.GetWidth());
            var material = new ShaderMaterial
            {
                Shader = mistShader
            };
            material.SetShaderParameter("mist_speed", layer.Speed);
            material.SetShaderParameter("ang_offset", layer.AngOffset);

            var mist = new Sprite2D
            {
                Name = layer.Name,
                Texture = mistTexture,
                Material = material,
                Centered = true,
                Position = new Vector2(0f, DeathMistCenterY),
                Scale = Vector2.One * (targetScale * 0.25f), // 从中心极小尺寸进场膨胀
                Modulate = new Color(0.90f, 0.93f, 0.87f, 0f), // 淡苍青米白调
                ZAsRelative = true,
                ZIndex = -1 // 相对 _deathVfxRoot(Z=20) 实际渲染在 19，位于背景之上、角色与白丝后方
            };
            vfxRoot.AddChild(mist);
            _deathMistSprites.Add(mist);
            _deathMistStartTween.TweenProperty(mist, "scale", Vector2.One * targetScale, DeathMistFadeInDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            _deathMistStartTween.TweenProperty(mist, "modulate:a", layer.PeakAlpha, DeathMistFadeInDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>T=1.58s：双层丝雾随化茧淡出并回收。</summary>
    private void FadeOutDeathMist()
    {
        List<Sprite2D> mistSprites = [.. _deathMistSprites];
        _deathMistSprites.Clear();
        try
        {
            _deathMistStartTween?.Kill();
            _deathMistFadeTween?.Kill();
        }
        catch (Exception)
        {
            // ignore
        }

        _deathMistStartTween = null;
        _deathMistFadeTween = null;

        int validCount = 0;
        _deathMistFadeTween = CreateTween();
        _deathMistFadeTween.SetParallel(true);
        foreach (Sprite2D mist in mistSprites)
        {
            if (mist == null || !GodotObject.IsInstanceValid(mist))
            {
                continue;
            }

            validCount++;
            // 退场不向内缩：在 0.28s 内继续向外扩散 ×1.12 同时淡出至 0。
            _deathMistFadeTween.TweenProperty(mist, "scale", mist.Scale * 1.12f, DeathMistFadeOutDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _deathMistFadeTween.TweenProperty(mist, "modulate:a", 0f, DeathMistFadeOutDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }

        if (validCount == 0)
        {
            _deathMistFadeTween = null;
            return;
        }

        _deathMistFadeTween.Chain().TweenCallback(Callable.From(() =>
        {
            foreach (Sprite2D mist in mistSprites)
            {
                if (mist != null && GodotObject.IsInstanceValid(mist))
                {
                    mist.QueueFree();
                }
            }
        }));
    }

    /// <summary>T=0 受死初爆：1×5 切帧后的 5 帧 AtlasTexture（30 FPS）组成 22 条细锐丝光针芒（仅此一轮，T=1.33s 不再发射）。</summary>
    private void SpawnDeathEffectLinesRound()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        Node2D? vfxRoot = _deathVfxRoot;
        if (vfxRoot == null || !GodotObject.IsInstanceValid(vfxRoot))
        {
            return;
        }

        List<Texture2D> frames = GetOrLoadDeathBlastLineFrames();
        if (frames.Count == 0)
        {
            Log.Warn("[SilksongMod] 死亡爆丝线 5 帧精灵表缺失，跳过 Hornet Death Effect Lines");
            return;
        }

        CanvasItemMaterial? material = ResolveDeathMaterial(frames[0], "death_blast_lines");
        const string lineKey = "death_effect_lines";
        SpriteFrames lineFrames = new();
        lineFrames.AddAnimation(lineKey);
        foreach (Texture2D frameTexture in frames)
        {
            lineFrames.AddFrame(new StringName(lineKey), frameTexture, 1.0f);
        }

        lineFrames.SetAnimationSpeed(new StringName(lineKey), 30f);
        lineFrames.SetAnimationLoop(new StringName(lineKey), true);

        var lineRoot = new Node2D
        {
            Name = "DeathEffectLinesInitial",
            Position = Vector2.Zero,
            ZIndex = 4
        };
        vfxRoot.AddChild(lineRoot);

        const int count = DeathEffectLineInitialCount;
        float maxDuration = 0f;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.Tau / count + 0.19f + ((i % 4) - 1) * 0.055f;
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float distance = 320f + (i % 9) * 20f; // 320~480px
            float duration = 0.34f + (i % 5) * 0.02f; // 0.34~0.42s
            maxDuration = Mathf.Max(maxDuration, duration);
            float scaleY = 0.24f + (i % 4) * 0.045f;
            float startScaleX = 0.55f + (i % 6) * 0.05f; // 0.55~0.80
            float endScaleX = 1.25f + (i % 6) * 0.10f;   // 1.25~1.75

            var ray = new AnimatedSprite2D
            {
                Name = $"DeathEffectLine{i}",
                SpriteFrames = lineFrames,
                Animation = lineKey,
                Material = material,
                Centered = true,
                Position = direction * 22f,
                Rotation = angle,
                Scale = new Vector2(startScaleX, scaleY),
                Modulate = new Color(1f, 1f, 1f, 0.95f),
                ZIndex = 1
            };
            lineRoot.AddChild(ray);
            ray.Play(new StringName(lineKey));
            ray.Frame = i % frames.Count;
            ray.FrameProgress = 0f;

            Tween? rayTween = ray.CreateTween();
            rayTween.SetParallel(true);
            rayTween.TweenProperty(ray, "position", direction * distance, duration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            rayTween.TweenProperty(ray, "scale", new Vector2(endScaleX, scaleY), duration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            rayTween.TweenProperty(ray, "rotation", angle + ((i % 2 == 0) ? 0.16f : -0.16f), duration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            rayTween.TweenProperty(ray, "modulate:a", 0f, 0.11f)
                .SetDelay(Mathf.Max(0.05f, duration - 0.12f))
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }

        Tween? cleanupTween = lineRoot.CreateTween();
        cleanupTween.TweenInterval(maxDuration + 0.16f);
        cleanupTween.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(lineRoot))
            {
                lineRoot.QueueFree();
            }
        }));

        Log.Info($"[SilksongMod] 死亡初爆丝光发射: rays={count}, frames={frames.Count}");
    }

    /// <summary>T=0 受死黑点碎粒：16 颗纯黑抗锯齿小圆点（12×12 代码缓存 ImageTexture），向外飞散 140~290px + 轻微重力，0.45~0.65s 淡出。</summary>
    private void SpawnDeathBlackDots()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        Node2D? vfxRoot = _deathVfxRoot;
        if (vfxRoot == null || !GodotObject.IsInstanceValid(vfxRoot))
        {
            return;
        }

        ImageTexture? dotTexture = GetOrCreateDeathBlackDotTexture();
        if (dotTexture == null)
        {
            return;
        }

        var dotRoot = new Node2D
        {
            Name = "DeathBlackDots",
            Position = Vector2.Zero,
            ZIndex = 6
        };
        vfxRoot.AddChild(dotRoot);

        float maxDuration = 0f;
        for (int i = 0; i < DeathBlackDotCount; i++)
        {
            float angle = i * Mathf.Tau / DeathBlackDotCount + ((i % 3) - 1) * 0.13f;
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float distance = 140f + (i % 7) * 25f; // 140~290px
            float duration = 0.45f + (i % 5) * 0.05f; // 0.45~0.65s
            maxDuration = Mathf.Max(maxDuration, duration);
            float gravity = 120f + (i % 3) * 20f;
            float pointScale = 0.65f + (i % 4) * 0.14f;

            var dot = new Sprite2D
            {
                Name = $"DeathBlackDot{i}",
                Texture = dotTexture,
                Centered = true,
                Position = Vector2.Zero,
                Scale = Vector2.One * pointScale,
                Modulate = Colors.White,
                ZIndex = 1
            };
            dotRoot.AddChild(dot);

            Tween? motion = dot.CreateTween();
            motion.TweenMethod(Callable.From<float>(progress =>
            {
                if (!GodotObject.IsInstanceValid(dot))
                {
                    return;
                }

                float t = progress * duration;
                float ease = 1f - (1f - progress) * (1f - progress);
                dot.Position = direction * distance * ease + new Vector2(0f, 0.5f * gravity * t * t);
            }), 0f, 1f, duration).SetTrans(Tween.TransitionType.Linear);

            Tween? fade = dot.CreateTween();
            fade.TweenInterval(Mathf.Max(0.05f, duration - 0.25f));
            fade.TweenProperty(dot, "modulate:a", 0f, 0.25f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }

        Tween? cleanupTween = dotRoot.CreateTween();
        cleanupTween.TweenInterval(maxDuration + 0.10f);
        cleanupTween.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(dotRoot))
            {
                dotRoot.QueueFree();
            }
        }));
    }

    private static ImageTexture? GetOrCreateDeathBlackDotTexture()
    {
        if (_deathBlackDotTexture != null && GodotObject.IsInstanceValid(_deathBlackDotTexture))
        {
            return _deathBlackDotTexture;
        }

        try
        {
            const int size = 12;
            Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            float center = (size - 1) * 0.5f;
            const float radius = 5.1f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    float alpha = Mathf.Clamp(radius + 0.75f - dist, 0f, 1f);
                    image.SetPixel(x, y, new Color(0f, 0f, 0f, alpha));
                }
            }

            _deathBlackDotTexture = ImageTexture.CreateFromImage(image);
            return _deathBlackDotTexture;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 创建死亡黑点粒子贴图失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>原版 Death Flash（Attack Flash 4 帧 @18 FPS）：upwardPillar=true 为 T=1.33s 底部抵身、顶部冲屏的纯白冲天光柱；false 为破茧星芒。</summary>
    private void SpawnDeathFlashBurst(Node2D parent, float baseScale, float alpha, int zIndex, bool upwardPillar)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            return;
        }

        List<Texture2D> frames = GetOrLoadDeathFlashFrames();
        if (frames.Count == 0)
        {
            return;
        }

        CanvasItemMaterial? material = ResolveDeathMaterial(frames[0], "death_flash");
        SpriteFrames flashFrames = BuildDeathFlashSpriteFrames(frames);
        float clipDuration = frames.Count / DeathFlashFps;

        var flashRoot = new Node2D
        {
            Name = "DeathFlash",
            Position = Vector2.Zero,
            ZIndex = zIndex
        };
        parent.AddChild(flashRoot);

        float startScaleX;
        float startScaleY;
        float endScaleX;
        float endScaleY;
        Vector2 mainPosition;
        float mainRotationDeg;
        if (upwardPillar)
        {
            // 光柱朝上：Rotation=-88° 近垂直向上，位置 -380 让底部抵在倒地大黄蜂身上，绝不往下捅穿地板。
            startScaleX = baseScale * 0.78f;
            startScaleY = baseScale * 1.35f;
            endScaleX = baseScale * 1.05f;
            endScaleY = baseScale * 1.75f;
            mainPosition = new Vector2(0f, -380f);
            mainRotationDeg = -88f;
        }
        else
        {
            // 破茧复活居中星芒强光。
            startScaleX = baseScale;
            startScaleY = baseScale;
            endScaleX = baseScale * 1.30f;
            endScaleY = baseScale * 1.30f;
            mainPosition = Vector2.Zero;
            mainRotationDeg = 0f;
        }

        var main = new AnimatedSprite2D
        {
            Name = "DeathFlashMain",
            SpriteFrames = flashFrames,
            Animation = DeathFlashAnimationKey,
            Material = material,
            Centered = true,
            Position = mainPosition,
            Rotation = Mathf.DegToRad(mainRotationDeg),
            Scale = new Vector2(startScaleX, startScaleY),
            Modulate = new Color(1f, 1f, 1f, alpha),
            ZIndex = 1
        };
        flashRoot.AddChild(main);
        main.Play(new StringName(DeathFlashAnimationKey));
        Tween? mainTween = main.CreateTween();
        mainTween.TweenProperty(main, "scale", new Vector2(endScaleX, endScaleY), clipDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        // 身体中心（Position=Zero）保留明亮 death_flash_00 星芒核心闪光（Scale 1.0→1.8，0.16s 淡出）。
        var core = new Sprite2D
        {
            Name = "DeathFlashCore",
            Texture = frames[0],
            Material = material,
            Centered = true,
            Position = Vector2.Zero,
            Rotation = 0f,
            Scale = Vector2.One * (baseScale * 1.0f),
            Modulate = new Color(1f, 1f, 1f, alpha),
            ZIndex = 2
        };
        flashRoot.AddChild(core);
        Tween? coreTween = core.CreateTween();
        coreTween.SetParallel(true);
        coreTween.TweenProperty(core, "scale", Vector2.One * (baseScale * 1.8f), 0.16f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        coreTween.TweenProperty(core, "modulate:a", 0f, 0.16f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);

        ScheduleDeathFlashCleanup(flashRoot, clipDuration);
    }

    private const string DeathFlashAnimationKey = "death_flash";

    private static SpriteFrames BuildDeathFlashSpriteFrames(List<Texture2D> frames)
    {
        SpriteFrames flashFrames = new();
        flashFrames.AddAnimation(DeathFlashAnimationKey);
        foreach (Texture2D frameTexture in frames)
        {
            flashFrames.AddFrame(new StringName(DeathFlashAnimationKey), frameTexture, 1.0f);
        }

        flashFrames.SetAnimationSpeed(new StringName(DeathFlashAnimationKey), DeathFlashFps);
        flashFrames.SetAnimationLoop(new StringName(DeathFlashAnimationKey), false);
        return flashFrames;
    }

    private static void ScheduleDeathFlashCleanup(Node2D flashRoot, float clipDuration)
    {
        Tween? cleanupTween = flashRoot.CreateTween();
        cleanupTween.TweenInterval(clipDuration + 0.03f);
        cleanupTween.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(flashRoot))
            {
                flashRoot.QueueFree();
            }
        }));
    }

    private static Shader GetOrCreateDeathSilkScrollShader()
    {
        if (_deathSilkScrollShader != null && GodotObject.IsInstanceValid(_deathSilkScrollShader))
        {
            return _deathSilkScrollShader;
        }

        _deathSilkScrollShader = new Shader
        {
            Code = @"shader_type canvas_item;
uniform float scroll_speed = 2.2;
uniform float phase_offset = 0.0;
uniform float curve_strength = 0.0;
varying vec4 v_modulate;
void vertex() {
    v_modulate = COLOR;
}
void fragment() {
    // UV.y = 1.0 为贴图底端（锚定大黄蜂身体中心），UV.y = 0.0 为外端尖梢。
    // dist 从身体(0)到外端(1)递增；UV.y + TIME * scroll_speed 让纹理由身体中心向远端高速喷出！
    float dist = 1.0 - UV.y;
    float bend = curve_strength * dist * dist + 0.018 * sin(dist * 5.0 - TIME * 4.5 + phase_offset * 6.28318);
    float sample_x = UV.x + bend;
    if (sample_x < 0.0 || sample_x > 1.0) {
        COLOR = vec4(0.0);
    } else {
        vec2 uv = vec2(sample_x, fract(UV.y + TIME * scroll_speed + phase_offset));
        vec4 base = texture(TEXTURE, uv);
        // 根部(UV.y=1.0)极短柔和过渡，远端(UV.y=0.0)拉长自然飘散
        float root_fade = smoothstep(1.0, 0.93, UV.y);
        float tip_fade = smoothstep(0.0, 0.30, UV.y);
        float edge_fade = root_fade * tip_fade;
        COLOR = vec4(base.rgb * v_modulate.rgb, clamp(base.a * 1.5, 0.0, 1.0) * edge_fade * v_modulate.a);
    }
}
"
        };
        return _deathSilkScrollShader;
    }

    private static Shader GetOrCreateDeathWebMistShader()
    {
        if (_deathWebMistShader != null && GodotObject.IsInstanceValid(_deathWebMistShader))
        {
            return _deathWebMistShader;
        }

        _deathWebMistShader = new Shader
        {
            Code = @"shader_type canvas_item;
uniform float mist_speed = 0.42;
uniform float radial_tile = 1.65;
uniform float ang_repeat = 3.0;
uniform float ang_offset = 0.0;
uniform float alpha_boost = 2.4;
varying vec4 v_modulate;
void vertex() {
    v_modulate = COLOR;
}
void fragment() {
    vec2 p = UV - vec2(0.5);
    float r = length(p);
    // 极坐标角度 0..1，乘以整数 ang_repeat 保证 360° 无任何接缝
    float ang = atan(p.y, p.x) / 6.2831853 + 0.5;
    vec2 sample_uv = vec2(
        fract(ang * ang_repeat + ang_offset),
        fract(r * radial_tile - TIME * mist_speed)
    );
    vec4 base = texture(TEXTURE, sample_uv);
    // 角色正中心略留透亮空间不糊死，外缘平滑羽化
    float inner_mask = smoothstep(0.02, 0.14, r);
    float outer_mask = 1.0 - smoothstep(0.22, 0.495, r);
    float alpha = clamp(base.a * alpha_boost, 0.0, 1.0) * inner_mask * outer_mask * v_modulate.a;
    COLOR = vec4(base.rgb * v_modulate.rgb, alpha);
}
"
        };
        return _deathWebMistShader;
    }

    /// <summary>T=1.58s：强光后丝束绝不往内缩！保持向外略微扩张 1.0→1.14，并于 0.24s 内干脆淡出。</summary>
    private void DisperseDeathStrandsVfx()
    {
        Node2D? strandsRoot = _deathStrandsRoot;
        if (strandsRoot == null || !GodotObject.IsInstanceValid(strandsRoot))
        {
            return;
        }

        strandsRoot.Scale = Vector2.One;
        strandsRoot.Modulate = Colors.White;
        _deathStrandsConvergeTween = CreateTween();
        _deathStrandsConvergeTween.TweenMethod(Callable.From<float>(ApplyDeathStrandsDisperse), 0f, 1f, DeathStrandsDisperseDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void ApplyDeathStrandsDisperse(float progress)
    {
        Node2D? strandsRoot = _deathStrandsRoot;
        if (strandsRoot == null || !GodotObject.IsInstanceValid(strandsRoot))
        {
            return;
        }

        float t = Mathf.Clamp(progress, 0f, 1f);
        strandsRoot.Scale = Vector2.One * Mathf.Lerp(1f, 1.14f, t);
        strandsRoot.Modulate = new Color(1f, 1f, 1f, 1f - t);
    }

    /// <summary>
    /// T≈1.58s 原位凝聚显形原版 Hornet Cocoon Corpse 静止态：
    /// 仅背丝（death_back_thread，低透明度 0.35）+ 纯白茧壳（death_cocoon_shell，Mix，高约 205px）。
    /// 严禁在静止态创建/显示 death_cocoon_core（原版 Core 在 Next Frame 即被禁用隐藏）。
    /// </summary>
    private void SpawnDeathCocoon()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        Node2D? cocoonRoot = _deathCocoonRoot;
        if (cocoonRoot == null || !GodotObject.IsInstanceValid(cocoonRoot))
        {
            return;
        }

        Texture2D? backThreadTexture = GetOrLoadDeathBackThreadTexture();
        Texture2D? shellTexture = GetOrLoadDeathCocoonShellTexture();
        Log.Info($"[SilksongMod] 死亡化茧显形: back_thread={backThreadTexture != null}, shell={shellTexture != null}, core=静止禁用隐藏");

        if (cocoonRoot.GetChildCount() == 0)
        {
            BuildDeathCocoonLayers(cocoonRoot);
        }

        cocoonRoot.Position = _deathCocoonBasePosition;
        cocoonRoot.Scale = Vector2.One * DeathCocoonStartScale;
        cocoonRoot.Modulate = new Color(1f, 1f, 1f, 0f);
        cocoonRoot.Visible = true;
        _deathCocoonShown = true;

        _deathCocoonFloatTween?.Kill();
        _deathCocoonFloatTween = null;
        _deathCocoonRevealTween = cocoonRoot.CreateTween();
        _deathCocoonRevealTween.TweenProperty(cocoonRoot, "scale", Vector2.One, DeathCocoonRevealDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _deathCocoonRevealTween.Parallel().TweenProperty(cocoonRoot, "modulate:a", 1f, DeathCocoonRevealDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _deathCocoonRevealTween.TweenCallback(Callable.From(StartDeathCocoonFloatTween));
    }

    private void BuildDeathCocoonLayers(Node2D cocoonRoot)
    {
        // 1. 低透明度淡白背丝（death_back_thread，透明底 Mix，旋转 90° 竖直）。
        Texture2D? backThread = GetOrLoadDeathBackThreadTexture();
        if (backThread != null)
        {
            var backThreadSprite = new Sprite2D
            {
                Name = "CocoonBackThread",
                Texture = backThread,
                Material = ResolveDeathMaterial(backThread, "death_back_thread"),
                Centered = true,
                Position = Vector2.Zero,
                Rotation = Mathf.Pi / 2f,
                Scale = Vector2.One * DeathCocoonBackThreadScale,
                Modulate = new Color(1f, 1f, 1f, DeathCocoonBackThreadAlpha),
                ZIndex = 0
            };
            cocoonRoot.AddChild(backThreadSprite);
            _deathCocoonBackThread = backThreadSprite;
        }

        // 2. 纯白丝茧外壳（death_cocoon_shell，透明底 Mix，最终显示高度约 205px）。
        Texture2D? shell = GetOrLoadDeathCocoonShellTexture();
        if (shell != null)
        {
            var shellSprite = new Sprite2D
            {
                Name = "CocoonShell",
                Texture = shell,
                Material = ResolveDeathMaterial(shell, "death_cocoon_shell"),
                Centered = true,
                Position = Vector2.Zero,
                Scale = Vector2.One * DeathCocoonDisplayScale,
                Modulate = Colors.White,
                ZIndex = 1
            };
            cocoonRoot.AddChild(shellSprite);
            _deathCocoonShell = shellSprite;
        }
    }

    private void StartDeathCocoonFloatTween()
    {
        if (!_deathSequenceActive)
        {
            return;
        }

        Node2D? cocoonRoot = _deathCocoonRoot;
        if (cocoonRoot == null || !GodotObject.IsInstanceValid(cocoonRoot))
        {
            return;
        }

        float baseY = _deathCocoonBasePosition.Y;
        _deathCocoonFloatTween = cocoonRoot.CreateTween();
        _deathCocoonFloatTween.SetLoops();
        _deathCocoonFloatTween.TweenProperty(cocoonRoot, "position:y", baseY + DeathCocoonFloatAmplitude, DeathCocoonFloatQuarterPeriod)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _deathCocoonFloatTween.TweenProperty(cocoonRoot, "position:y", baseY, DeathCocoonFloatQuarterPeriod)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _deathCocoonFloatTween.TweenProperty(cocoonRoot, "position:y", baseY - DeathCocoonFloatAmplitude, DeathCocoonFloatQuarterPeriod)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _deathCocoonFloatTween.TweenProperty(cocoonRoot, "position:y", baseY, DeathCocoonFloatQuarterPeriod)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
    }

    /// <summary>
    /// 原版破茧复活演出（Hornet Cocoon Corpse Break + Core Dissolve -> Hornet 本体现身）：
    /// T=0.00s：播放 hornet_cocoon_break.wav（-2 dB），丝茧外壳/背丝立即消失，原位出现黑色大黄蜂剪影并轻抖，
    ///          同时爆发 Cocoon Chunk Particle（10 块碎片）与 Pt Break（18 条丝粒）；
    /// T=0.25s：黑色剪影位置喷出 Pt Spider Fall/Scuttle（12 只小蜘蛛受重力坠落），黑核 0.10s 淡出；
    /// T=0.35s：本体现身（Modulate.A 0→1，0.15s + 轻微白闪），坐标/缩放归位并切回 Idle。
    /// </summary>
    public void PlayReviveFromCocoonSequence()
    {
        if (_reviveSequenceActive)
        {
            return;
        }

        if (!_deathSequenceActive)
        {
            CancelDeathAndRestoreIdle();
            return;
        }

        Log.Info("[SilksongMod] 触发大黄蜂破茧复活演出 (Break -> Core Dissolve -> Hornet)");
        _reviveSequenceActive = true;

        // 立即停掉死亡时间轴/悬停/收束，隐藏白壳与背丝（原版 Break 状态）。
        KillDeathTweens();
        if (_deathCocoonRoot != null && GodotObject.IsInstanceValid(_deathCocoonRoot))
        {
            _deathCocoonRoot.Visible = false;
        }
        if (_deathVfxRoot != null && GodotObject.IsInstanceValid(_deathVfxRoot))
        {
            _deathVfxRoot.Visible = false;
        }
        _deathCocoonShown = false;

        // 确保本体现在为隐藏（死亡淡出后的状态），后续 T=0.35s 再显现。
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Position = _deathBaseVisualPosition;
            visuals.Scale = _deathBaseVisualScale;
            Color modulate = visuals.Modulate;
            visuals.Modulate = new Color(modulate.R, modulate.G, modulate.B, 0f);
        }

        AnimatedSprite2D? body = BodySprite;
        if (body != null && GodotObject.IsInstanceValid(body))
        {
            body.Stop();
        }

        // 原版 Hit 轻击音 + Break 主音（Hit 低增益点缀，主音 -2 dB）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.HornetCocoonHitSfx, CocoonHitSfxGainOffsetDb);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.HornetCocoonBreakSfx, CocoonBreakSfxGainOffsetDb);

        CreateReviveVfxRoot();
        SpawnReviveCocoonChunks();
        SpawnReviveWebBurst();
        SpawnReviveCore();

        if (IsInsideTree())
        {
            _reviveSequenceTween = CreateTween();
            _reviveSequenceTween.TweenInterval(ReviveCoreHoldDuration);
            _reviveSequenceTween.TweenCallback(Callable.From(OnReviveCoreHoldFinished));
            _reviveSequenceTween.TweenInterval(ReviveBodyRevealTime - ReviveCoreHoldDuration);
            _reviveSequenceTween.TweenCallback(Callable.From(OnReviveBodyRevealTimeReached));
        }
        else
        {
            OnReviveCoreHoldFinished();
            OnReviveBodyRevealTimeReached();
        }
    }

    private void CreateReviveVfxRoot()
    {
        if (_reviveVfxRoot != null && GodotObject.IsInstanceValid(_reviveVfxRoot))
        {
            _reviveVfxRoot.QueueFree();
        }

        _reviveVfxRoot = new Node2D
        {
            Name = "HornetReviveVfxRoot",
            Position = _deathCocoonBasePosition,
            ZIndex = 20
        };
        AddChild(_reviveVfxRoot);
        _reviveCoreSprite = null;
    }

    /// <summary>T=0：Cocoon Chunk Particle — death_cocoon_chunks 4 帧 Mix，10 块黑白茧壳碎块向四周抛射、旋转、受重力下落淡出 ~0.8s。</summary>
    private void SpawnReviveCocoonChunks()
    {
        Node2D? reviveRoot = _reviveVfxRoot;
        if (reviveRoot == null || !GodotObject.IsInstanceValid(reviveRoot))
        {
            return;
        }

        List<Texture2D> frames = GetOrLoadDeathCocoonChunkFrames();
        if (frames.Count == 0)
        {
            return;
        }

        Texture2D? baseTexture = GetOrLoadDeathCocoonChunksBaseTexture();
        CanvasItemMaterial? material = ResolveDeathMaterial(baseTexture, "death_cocoon_chunks");
        float duration = ReviveChunkDuration;
        for (int i = 0; i < ReviveChunkCount; i++)
        {
            float angle = i * Mathf.Tau / ReviveChunkCount + ((i % 3) - 1) * 0.11f;
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float speedX = 78f + (i % 5) * 18f;
            float speedY = -55f - (i % 4) * 16f + Mathf.Sin(angle) * 35f;
            Vector2 velocity = new(direction.X * speedX, speedY);
            float gravity = 190f + (i % 3) * 28f;
            float spin = ((i % 2 == 0) ? 1f : -1f) * (3.4f + (i % 4) * 0.85f);
            float baseRotation = angle + ((i % 4) - 2) * 0.3f;
            float scale = 0.30f + (i % 4) * 0.045f;

            var chunk = new Sprite2D
            {
                Name = $"CocoonChunk{i}",
                Texture = frames[i % frames.Count],
                Material = material,
                Centered = true,
                Position = Vector2.Zero,
                Rotation = baseRotation,
                Scale = Vector2.One * scale,
                Modulate = Colors.White,
                ZIndex = 2
            };
            reviveRoot.AddChild(chunk);

            Tween? motion = chunk.CreateTween();
            motion.TweenMethod(Callable.From<float>(progress =>
            {
                if (!GodotObject.IsInstanceValid(chunk))
                {
                    return;
                }

                float t = progress * duration;
                chunk.Position = velocity * t + new Vector2(0f, 0.5f * gravity * t * t);
                chunk.Rotation = baseRotation + spin * t;
            }), 0f, 1f, duration).SetTrans(Tween.TransitionType.Linear);

            Tween? fade = chunk.CreateTween();
            fade.TweenInterval(duration - 0.25f);
            fade.TweenProperty(chunk, "modulate:a", 0f, 0.25f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }
    }

    /// <summary>T=0：Pt Break — death_web_particle 4 帧 Mix，18 条白丝粒向四周爆散旋转飘飞 ~0.7s。</summary>
    private void SpawnReviveWebBurst()
    {
        Node2D? reviveRoot = _reviveVfxRoot;
        if (reviveRoot == null || !GodotObject.IsInstanceValid(reviveRoot))
        {
            return;
        }

        List<Texture2D> frames = GetOrLoadDeathWebParticleFrames();
        if (frames.Count == 0)
        {
            return;
        }

        Texture2D? baseTexture = GetOrLoadDeathWebParticleBaseTexture();
        CanvasItemMaterial? material = ResolveDeathMaterial(baseTexture, "death_web_particle");
        const string breakKey = "pt_break_web";
        SpriteFrames breakFrames = new();
        breakFrames.AddAnimation(breakKey);
        foreach (Texture2D frameTexture in frames)
        {
            breakFrames.AddFrame(new StringName(breakKey), frameTexture, 1.0f);
        }

        breakFrames.SetAnimationSpeed(new StringName(breakKey), 30f);
        breakFrames.SetAnimationLoop(new StringName(breakKey), true);
        float duration = ReviveWebBurstDuration;

        for (int i = 0; i < ReviveWebBurstCount; i++)
        {
            float angle = i * Mathf.Tau / ReviveWebBurstCount + ((i % 4) - 1) * 0.05f;
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float speed = 78f + (i % 5) * 16f;
            float spin = ((i % 2 == 0) ? 1f : -1f) * (2.0f + (i % 4) * 0.42f);
            float scale = 0.72f + (i % 3) * 0.14f;
            float distance = speed * duration;

            var web = new AnimatedSprite2D
            {
                Name = $"PtBreakWeb{i}",
                SpriteFrames = breakFrames,
                Animation = breakKey,
                Material = material,
                Centered = true,
                Position = Vector2.Zero,
                Rotation = angle,
                Scale = Vector2.One * scale,
                Modulate = Colors.White,
                ZIndex = 2
            };
            reviveRoot.AddChild(web);
            web.Play(new StringName(breakKey));
            web.Frame = i % Mathf.Max(1, frames.Count);
            web.FrameProgress = 0f;

            Tween? motion = web.CreateTween();
            motion.TweenMethod(Callable.From<float>(progress =>
            {
                if (!GodotObject.IsInstanceValid(web))
                {
                    return;
                }

                float eased = 1f - (1f - progress) * (1f - progress);
                web.Position = direction * distance * eased;
                web.Rotation = angle + spin * progress * duration;
            }), 0f, 1f, duration).SetTrans(Tween.TransitionType.Linear);

            Tween? fade = web.CreateTween();
            fade.TweenInterval(duration - 0.25f);
            fade.TweenProperty(web, "modulate:a", 0f, 0.25f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }
    }

    /// <summary>T=0：原版 Core 黑色大黄蜂剪影在丝茧原位瞬间现身（Mix）并轻微抖动保持 0.25s。</summary>
    private void SpawnReviveCore()
    {
        Node2D? reviveRoot = _reviveVfxRoot;
        if (reviveRoot == null || !GodotObject.IsInstanceValid(reviveRoot))
        {
            return;
        }

        Texture2D? coreTexture = GetOrLoadDeathCocoonCoreTexture();
        if (coreTexture == null)
        {
            return;
        }

        var core = new Sprite2D
        {
            Name = "ReviveCore",
            Texture = coreTexture,
            Material = ResolveDeathMaterial(coreTexture, "death_cocoon_core"),
            Centered = true,
            Position = Vector2.Zero,
            Scale = Vector2.One * DeathCocoonDisplayScale,
            Modulate = Colors.White,
            ZIndex = 3
        };
        reviveRoot.AddChild(core);
        _reviveCoreSprite = core;

        _reviveCoreJitterTween = core.CreateTween();
        _reviveCoreJitterTween.TweenMethod(Callable.From<float>(progress =>
        {
            if (!GodotObject.IsInstanceValid(core))
            {
                return;
            }

            float elapsed = Mathf.Clamp(progress, 0f, 1f) * ReviveCoreHoldDuration;
            float amplitude = 1.2f;
            core.Position = new Vector2(
                Mathf.Sin(elapsed * Mathf.Tau * 34f) * amplitude,
                Mathf.Sin(elapsed * Mathf.Tau * 41f) * amplitude * 0.6f);
        }), 0f, 1f, ReviveCoreHoldDuration).SetTrans(Tween.TransitionType.Linear);
    }

    /// <summary>T=0.25s：喷出 12 只小蜘蛛粒受重力坠落四散，同时黑核在 0.10s 内淡出。</summary>
    private void OnReviveCoreHoldFinished()
    {
        if (!_reviveSequenceActive)
        {
            return;
        }

        try
        {
            _reviveCoreJitterTween?.Kill();
            _reviveCoreJitterTween = null;

            Sprite2D? core = _reviveCoreSprite;
            if (core != null && GodotObject.IsInstanceValid(core))
            {
                core.Position = Vector2.Zero;
                _reviveCoreFadeTween = core.CreateTween();
                _reviveCoreFadeTween.TweenProperty(core, "modulate:a", 0f, ReviveCoreFadeDuration)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
            }

            SpawnReviveSpiders();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 破茧黑核消散演出失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>T=0.25s：Pt Spider Fall/Scuttle — death_spiders 4 帧 Mix，12 只黑蜘蛛受重力向下坠落并四散淡出 ~0.55s。</summary>
    private void SpawnReviveSpiders()
    {
        Node2D? reviveRoot = _reviveVfxRoot;
        if (reviveRoot == null || !GodotObject.IsInstanceValid(reviveRoot))
        {
            return;
        }

        List<Texture2D> frames = GetOrLoadDeathSpiderFrames();
        if (frames.Count == 0)
        {
            return;
        }

        Texture2D? baseTexture = GetOrLoadDeathSpidersBaseTexture();
        CanvasItemMaterial? material = ResolveDeathMaterial(baseTexture, "death_spiders");
        float duration = ReviveSpiderDuration;
        for (int i = 0; i < ReviveSpiderCount; i++)
        {
            float startX = ((i % 4) - 1.5f) * 8f;
            float startY = (((i * 3) % 5) - 2f) * 12f;
            float directionSign = (i % 2 == 0) ? 1f : -1f;
            float vx = directionSign * (24f + (i % 4) * 10f);
            float vy = -18f - (i % 3) * 10f;
            float gravity = 250f + (i % 3) * 28f;
            float spin = directionSign * (2.6f + (i % 4) * 0.5f);
            float scale = 0.86f + (i % 3) * 0.15f;

            var spider = new Sprite2D
            {
                Name = $"PtSpider{i}",
                Texture = frames[i % frames.Count],
                Material = material,
                Centered = true,
                Position = new Vector2(startX, startY),
                Rotation = (i % 4) * 0.35f,
                Scale = Vector2.One * scale,
                Modulate = Colors.White,
                ZIndex = 2
            };
            reviveRoot.AddChild(spider);

            Tween? motion = spider.CreateTween();
            motion.TweenMethod(Callable.From<float>(progress =>
            {
                if (!GodotObject.IsInstanceValid(spider))
                {
                    return;
                }

                float t = progress * duration;
                spider.Position = new Vector2(
                    startX + vx * t,
                    startY + vy * t + 0.5f * gravity * t * t);
                spider.Rotation = (i % 4) * 0.35f + spin * t;
            }), 0f, 1f, duration).SetTrans(Tween.TransitionType.Linear);

            Tween? fade = spider.CreateTween();
            fade.TweenInterval(Mathf.Max(0.05f, duration - 0.20f));
            fade.TweenProperty(spider, "modulate:a", 0f, 0.20f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }
    }

    /// <summary>T=0.35s：清理死亡容器，本体 Visuals 在原位 0.15s 淡入显现 + 轻微白闪并切回 Idle。</summary>
    private void OnReviveBodyRevealTimeReached()
    {
        if (!_reviveSequenceActive)
        {
            return;
        }

        CleanupDeathOnlyContainers();

        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Position = _deathBaseVisualPosition;
            visuals.Scale = _deathBaseVisualScale;
            visuals.Visible = true;
            Color modulate = visuals.Modulate;
            visuals.Modulate = new Color(modulate.R, modulate.G, modulate.B, 0f);

            _reviveBodyFadeTween = visuals.CreateTween();
            _reviveBodyFadeTween.TweenProperty(visuals, "modulate:a", 1f, ReviveBodyFadeInDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
        }

        AnimatedSprite2D? weaponVfx = WeaponVfx;
        if (weaponVfx != null && GodotObject.IsInstanceValid(weaponVfx))
        {
            weaponVfx.Stop();
            weaponVfx.Visible = false;
        }

        AnimatedSprite2D? body = BodySprite;
        if (body != null && GodotObject.IsInstanceValid(body))
        {
            body.Modulate = Colors.White;
            body.Visible = true;
        }

        _deathSequenceActive = false;
        _deathFinalStarted = false;
        _deathBurstTriggered = false;
        _deathBodyFaded = false;
        _deathCocoonShown = false;

        try
        {
            PlayBodyAction(IdleAnimation, 12f, loop: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 破茧复活后恢复大黄蜂 Idle 失败（已忽略）: {ex.Message}");
        }

        if (_creatureNode != null && GodotObject.IsInstanceValid(_creatureNode))
        {
            _creatureNode.SetAnimationTrigger("Idle");
        }

        SpawnReviveFlash();

        if (IsInsideTree())
        {
            _reviveCleanupTween = CreateTween();
            _reviveCleanupTween.TweenInterval(Mathf.Max(0.05f, ReviveVfxCleanupSeconds - ReviveBodyRevealTime));
            _reviveCleanupTween.TweenCallback(Callable.From(FinishReviveSequence));
        }
        else
        {
            FinishReviveSequence();
        }
    }

    /// <summary>破茧复活瞬间播放原版 Death Flash（Attack Flash 4 帧 @18 FPS，baseScale=0.65 星芒强光）。</summary>
    private void SpawnReviveFlash()
    {
        Node2D? reviveRoot = _reviveVfxRoot;
        if (reviveRoot == null || !GodotObject.IsInstanceValid(reviveRoot))
        {
            return;
        }

        SpawnDeathFlashBurst(reviveRoot, 0.65f, 1f, zIndex: 4, upwardPillar: false);
    }

    private void FinishReviveSequence()
    {
        CleanupReviveVfxRoot();
        _reviveSequenceActive = false;
    }

    /// <summary>取消未完成的死亡/破茧 Tween、销毁全部死亡与复活 VFX 容器，恢复可见/坐标/缩放并切回 Idle（新战斗/离房清理复用）。</summary>
    public void CancelDeathAndRestoreIdle()
    {
        KillDeathTweens();
        CleanupDeathContainers();

        _deathSequenceActive = false;
        _deathFinalStarted = false;
        _deathBurstTriggered = false;
        _deathBodyFaded = false;
        _deathCocoonShown = false;
        _reviveSequenceActive = false;

        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Position = _deathBaseVisualPosition;
            visuals.Scale = _deathBaseVisualScale;
            visuals.Visible = true;
            Color modulate = visuals.Modulate;
            visuals.Modulate = new Color(modulate.R, modulate.G, modulate.B, 1f);
        }

        _deathBaseVisualPosition = Vector2.Zero;
        _deathBaseVisualScale = Vector2.One;

        AnimatedSprite2D? weaponVfx = WeaponVfx;
        if (weaponVfx != null && GodotObject.IsInstanceValid(weaponVfx))
        {
            weaponVfx.Stop();
            weaponVfx.Visible = false;
        }

        AnimatedSprite2D? body = BodySprite;
        if (body != null && GodotObject.IsInstanceValid(body))
        {
            body.Modulate = Colors.White;
            body.Visible = true;
        }

        try
        {
            PlayBodyAction(IdleAnimation, 12f, loop: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 复活后恢复大黄蜂 Idle 失败（已忽略）: {ex.Message}");
        }

        if (_creatureNode != null && GodotObject.IsInstanceValid(_creatureNode))
        {
            _creatureNode.SetAnimationTrigger("Idle");
        }
    }

    private void KillDeathTweens()
    {
        try
        {
            _deathJitterTween?.Kill();
            _deathPhaseOneTween?.Kill();
            _deathExplodeTween?.Kill();
            _deathFinalDelayTween?.Kill();
            _deathFadeTween?.Kill();
            _deathStrandsStartTween?.Kill();
            _deathStrandsConvergeTween?.Kill();
            _deathCocoonAppearTween?.Kill();
            _deathCocoonRevealTween?.Kill();
            _deathCocoonFloatTween?.Kill();
            _deathMistSpawnTween?.Kill();
            _deathMistStartTween?.Kill();
            _deathMistFadeTween?.Kill();
            _reviveSequenceTween?.Kill();
            _reviveCoreJitterTween?.Kill();
            _reviveCoreFadeTween?.Kill();
            _reviveBodyFadeTween?.Kill();
            _reviveCleanupTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _deathJitterTween = null;
        _deathPhaseOneTween = null;
        _deathExplodeTween = null;
        _deathFinalDelayTween = null;
        _deathFadeTween = null;
        _deathStrandsStartTween = null;
        _deathStrandsConvergeTween = null;
        _deathCocoonAppearTween = null;
        _deathCocoonRevealTween = null;
        _deathCocoonFloatTween = null;
        _deathMistSpawnTween = null;
        _deathMistStartTween = null;
        _deathMistFadeTween = null;
        _reviveSequenceTween = null;
        _reviveCoreJitterTween = null;
        _reviveCoreFadeTween = null;
        _reviveBodyFadeTween = null;
        _reviveCleanupTween = null;
    }

    private void CleanupDeathOnlyContainers()
    {
        Node2D? vfxRoot = _deathVfxRoot;
        Node2D? cocoonRoot = _deathCocoonRoot;
        _deathVfxRoot = null;
        _deathCocoonRoot = null;
        _deathStrandsRoot = null;
        _deathCocoonBackThread = null;
        _deathCocoonShell = null;
        _deathMistSprites.Clear();
        _deathMistSpawnTween = null;
        _deathMistStartTween = null;
        _deathMistFadeTween = null;

        if (vfxRoot != null && GodotObject.IsInstanceValid(vfxRoot))
        {
            vfxRoot.Visible = false;
            vfxRoot.QueueFree();
        }

        if (cocoonRoot != null && GodotObject.IsInstanceValid(cocoonRoot))
        {
            cocoonRoot.Visible = false;
            cocoonRoot.QueueFree();
        }
    }

    private void CleanupReviveVfxRoot()
    {
        Node2D? reviveRoot = _reviveVfxRoot;
        _reviveVfxRoot = null;
        _reviveCoreSprite = null;
        if (reviveRoot != null && GodotObject.IsInstanceValid(reviveRoot))
        {
            reviveRoot.Visible = false;
            reviveRoot.QueueFree();
        }
    }

    private void CleanupDeathContainers()
    {
        CleanupDeathOnlyContainers();
        CleanupReviveVfxRoot();
    }

    private void OnBodyAnimationFinished()
    {
        // 死亡演出期间禁止把尸体切回 Idle（Death / Death_Final 结束由死亡时间轴接管）。
        if (_deathSequenceActive)
        {
            return;
        }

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
            frameIndex => GetBodyFramePath(animName, frameIndex));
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

    /// <summary>加载死亡/破茧演出单张原版贴图（CacheMode.Reuse 并按路径缓存；ReleaseCachedAssets 统一释放）。</summary>
    private static Texture2D? GetOrLoadDeathTexture(string path, string cacheKey)
    {
        if (SharedDeathVfxTextureCache.TryGetValue(cacheKey, out Texture2D? cached))
        {
            if (cached != null && GodotObject.IsInstanceValid(cached))
            {
                return cached;
            }

            SharedDeathVfxTextureCache.Remove(cacheKey);
        }

        if (!CheckPathExistsCached(path))
        {
            return null;
        }

        try
        {
            Texture2D? loaded = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
            if (loaded != null)
            {
                SharedDeathVfxTextureCache[cacheKey] = loaded;
            }

            return loaded;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 加载死亡/破茧演出贴图失败 {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>按 1×N 竖排裁切精灵表为 N 张 AtlasTexture 帧（CacheMode.Reuse + 路径缓存，退出/战后统一释放）。</summary>
    private static List<Texture2D> GetOrLoadDeathSheetFrames(string path, string cacheKey, int rows)
    {
        if (SharedDeathAtlasFrameCache.TryGetValue(cacheKey, out List<Texture2D>? cached))
        {
            return cached;
        }

        List<Texture2D> frames = [];
        Texture2D? atlas = GetOrLoadDeathTexture(path, cacheKey + "_base");
        if (atlas != null && rows > 0)
        {
            float width = atlas.GetWidth();
            float frameHeight = atlas.GetHeight() / (float)rows;
            for (int i = 0; i < rows; i++)
            {
                var frame = new AtlasTexture
                {
                    Atlas = atlas,
                    Region = new Rect2(0f, i * frameHeight, width, frameHeight)
                };
                frames.Add(frame);
            }
        }

        SharedDeathAtlasFrameCache[cacheKey] = frames;
        return frames;
    }

    /// <summary>
    /// 混合模式铁律：检测 PNG 背景边缘 Alpha；仅当背景为不透明（边缘 Alpha≈255，黑底白光素材）时用 Add，
    /// 透明底（边缘 Alpha=0）一律返回 null = 正常 Mix。检测结果按 cacheKey 缓存，避免每次演出重复扫描。
    /// </summary>
    private static CanvasItemMaterial? ResolveDeathMaterial(Texture2D? texture, string cacheKey)
    {
        if (texture == null)
        {
            return null;
        }

        if (!SharedDeathTextureAdditiveCache.TryGetValue(cacheKey, out bool useAdditive))
        {
            useAdditive = DetectOpaqueBackground(texture);
            SharedDeathTextureAdditiveCache[cacheKey] = useAdditive;
        }

        if (!useAdditive)
        {
            return null;
        }

        if (SharedDeathAddMaterialCache.TryGetValue(cacheKey, out CanvasItemMaterial? cachedMaterial)
            && cachedMaterial != null
            && GodotObject.IsInstanceValid(cachedMaterial))
        {
            return cachedMaterial;
        }

        var material = new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add
        };
        SharedDeathAddMaterialCache[cacheKey] = material;
        return material;
    }

    private static bool DetectOpaqueBackground(Texture2D texture)
    {
        try
        {
            Image? image = texture.GetImage();
            if (image == null)
            {
                return false;
            }

            if (image.IsCompressed())
            {
                image.Decompress();
            }

            int width = image.GetWidth();
            int height = image.GetHeight();
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            int stepX = Mathf.Max(1, width / 16);
            int stepY = Mathf.Max(1, height / 16);
            int samples = 0;
            int opaqueSamples = 0;
            for (int x = 0; x < width; x += stepX)
            {
                AccumulateEdgeAlpha(image.GetPixel(x, 0).A);
                AccumulateEdgeAlpha(image.GetPixel(x, height - 1).A);
            }

            for (int y = 0; y < height; y += stepY)
            {
                AccumulateEdgeAlpha(image.GetPixel(0, y).A);
                AccumulateEdgeAlpha(image.GetPixel(width - 1, y).A);
            }

            return samples > 0 && opaqueSamples * 2 > samples;

            void AccumulateEdgeAlpha(float alpha)
            {
                samples++;
                if (alpha >= 0.75f)
                {
                    opaqueSamples++;
                }
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static Texture2D? GetOrLoadDeathWebParticleBaseTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathWebParticleTexture, "death_web_particle_base");

    private static List<Texture2D> GetOrLoadDeathWebParticleFrames() =>
        GetOrLoadDeathSheetFrames(SilksongAssetPaths.HornetDeathWebParticleTexture, "death_web_particle_frames", 4);

    private static Texture2D? GetOrLoadDeathSilkHairTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathSilkHairTexture, "death_silk_hair");

    private static List<Texture2D> GetOrLoadDeathBlastLineFrames() =>
        GetOrLoadDeathSheetFrames(SilksongAssetPaths.HornetDeathBlastLinesTexture, "death_blast_lines_frames", 5);

    private static List<Texture2D> GetOrLoadDeathFlashFrames()
    {
        const string cacheKey = "death_flash_frames";
        if (SharedDeathAtlasFrameCache.TryGetValue(cacheKey, out List<Texture2D>? cached))
        {
            return cached;
        }

        List<Texture2D> frames = [];
        for (int i = 0; i < 4; i++)
        {
            Texture2D? frameTexture = GetOrLoadDeathTexture(
                SilksongAssetPaths.HornetDeathFlashFrame(i),
                $"death_flash_{i:00}");
            if (frameTexture != null)
            {
                frames.Add(frameTexture);
            }
        }

        SharedDeathAtlasFrameCache[cacheKey] = frames;
        return frames;
    }

    private static Texture2D? GetOrLoadDeathWebMistTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathWebMistTexture, "death_web_mist");

    private static Texture2D? GetOrLoadDeathCocoonChunksBaseTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathCocoonChunksTexture, "death_cocoon_chunks_base");

    private static List<Texture2D> GetOrLoadDeathCocoonChunkFrames() =>
        GetOrLoadDeathSheetFrames(SilksongAssetPaths.HornetDeathCocoonChunksTexture, "death_cocoon_chunks_frames", 4);

    private static Texture2D? GetOrLoadDeathSpidersBaseTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathSpidersTexture, "death_spiders_base");

    private static List<Texture2D> GetOrLoadDeathSpiderFrames() =>
        GetOrLoadDeathSheetFrames(SilksongAssetPaths.HornetDeathSpidersTexture, "death_spiders_frames", 4);

    private static Texture2D? GetOrLoadDeathBackThreadTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathBackThreadTexture, "death_back_thread");

    private static Texture2D? GetOrLoadDeathCocoonCoreTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathCocoonCoreTexture, "death_cocoon_core");

    private static Texture2D? GetOrLoadDeathCocoonShellTexture() =>
        GetOrLoadDeathTexture(SilksongAssetPaths.HornetDeathCocoonShellTexture, "death_cocoon_shell");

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
