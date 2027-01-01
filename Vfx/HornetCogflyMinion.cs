using System;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace SilksongMod.Vfx;

/// <summary>
/// 独立驻场视觉随从【齿轮蜂】（《丝之歌》真正猩红机械齿轮蜂 `Knight Hatchling Cln`）：
/// 每只在 <c>CombatVfxContainer</c> 中拥有自己的 AnimatedSprite2D 悬停实体（原图朝左，FlipH=true 朝右），
/// 完整 5 段动画：spawn 6 帧 @16 FPS 召唤展开 → fly 6 帧 @16 FPS 盘旋循环 →
/// 回合末 charge 4 帧 @18 FPS 蓄力 → dash 1 帧高速冲撞 → 命中 burst 6 帧 @18 FPS 爆裂火花 → 飞回切回 fly；
/// 在大黄蜂右上方半空按槽位错峰正弦上下浮游，并带头顶伤害标示（5 / 8）。
/// </summary>
public partial class HornetCogflyMinion : Node2D
{
    public const float SpawnFps = 16f;
    public const float FlyFps = 16f;
    public const float ChargeFps = 18f;
    public const float DashFps = 18f;
    public const float BurstFps = 18f;

    private const string SpawnAnim = "spawn";
    private const string FlyAnim = "fly";
    private const string ChargeAnim = "charge";
    private const string DashAnim = "dash";
    private const string BurstAnim = "burst";
    private const float SpriteScale = 0.85f;
    private static readonly Color PollipTintColor = new(0.86f, 0.52f, 1.0f, 1f);

    /// <summary>前 4 个确定性悬停槽位（相对大黄蜂受击中心的右上方半空偏移）。</summary>
    private static readonly Vector2[] SlotOffsets =
    [
        new Vector2(76f, -196f),
        new Vector2(124f, -166f),
        new Vector2(172f, -190f),
        new Vector2(208f, -144f),
    ];

    private static readonly float[] PhaseOffsets = [0f, 1.6f, 3.1f, 4.7f];

    private Creature? _ownerCreature;
    private int _slotIndex;
    private int _damage;
    private SpriteFrames? _frames;
    private AnimatedSprite2D? _sprite;
    private Label? _damageLabel;
    private Tween? _moveTween;
    private bool _dashing;
    private bool _pollipTinted;
    private float _bobTime;

    /// <summary>在加入场景树前配置随从归属、槽位、伤害、共享帧资源与花芯囊紫毒染色状态。</summary>
    public void Configure(Creature owner, int slotIndex, int damage, SpriteFrames frames, bool pollipTinted = false)
    {
        _ownerCreature = owner;
        _slotIndex = Math.Max(0, slotIndex);
        _damage = damage;
        _frames = frames;
        _pollipTinted = pollipTinted;
        _bobTime = PhaseOffsets[_slotIndex % PhaseOffsets.Length] + _slotIndex * 0.37f;
        ZIndex = 20;
    }

    /// <summary>更新花芯囊紫毒染色（纯表现层）。</summary>
    public void SetPollipTint(bool tinted)
    {
        _pollipTinted = tinted;
        if (_sprite != null && GodotObject.IsInstanceValid(_sprite))
        {
            Color target = tinted ? PollipTintColor : Colors.White;
            if (_sprite.Modulate != target)
            {
                _sprite.Modulate = target;
            }
        }
    }

    public override void _Ready()
    {
        base._Ready();

        if (_frames != null)
        {
            _sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = _frames,
                // 原图朝左，FlipH=true 翻转后朝右面向敌人
                FlipH = true,
                Scale = Vector2.One * SpriteScale,
            };
            AddChild(_sprite);
            if (_pollipTinted)
            {
                _sprite.Modulate = PollipTintColor;
            }

            _sprite.AnimationFinished += OnAnimationFinished;
            // 召唤展开（spawn）播完由 OnAnimationFinished 自动切 fly 盘旋循环。
            PlayAnimation(SpawnAnim);
        }

        _damageLabel = new Label
        {
            Name = "DamageLabel",
            Text = _damage.ToString(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Position = new Vector2(-24f, -78f),
            Size = new Vector2(48f, 30f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _damageLabel.AddThemeColorOverride("font_color", Colors.White);
        _damageLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _damageLabel.AddThemeConstantOverride("outline_size", 6);
        _damageLabel.AddThemeFontSizeOverride("font_size", 24);
        AddChild(_damageLabel);

        UpdateHoverPosition(_bobTime);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (_dashing || _ownerCreature == null || _ownerCreature.IsDead)
        {
            return;
        }

        _bobTime += (float)delta;
        UpdateHoverPosition(_bobTime);
    }

    /// <summary>更新头顶伤害标示（升级版覆盖低伤齿轮蜂时调用）。</summary>
    public void SetDamageLabel(int damage)
    {
        _damage = damage;
        if (_damageLabel != null && GodotObject.IsInstanceValid(_damageLabel))
        {
            _damageLabel.Text = damage.ToString();
        }
    }

    /// <summary>回合末冲撞前蓄力（切换 charge 动画）。</summary>
    public void BeginCharge()
    {
        PlayAnimation(ChargeAnim);
    }

    /// <summary>切换 dash 高速冲撞动画并冲向目标敌人。</summary>
    public void BeginDash(Vector2 targetPosition, float duration)
    {
        _dashing = true;
        KillMoveTween();
        PlayAnimation(DashAnim);
        if (!IsInsideTree())
        {
            GlobalPosition = targetPosition;
            return;
        }

        _moveTween = CreateTween();
        _moveTween.TweenProperty(this, "global_position", targetPosition, Mathf.Max(0.03f, duration))
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
    }

    /// <summary>命中瞬间播 burst 爆裂火花动画（6 帧 @18 FPS）。</summary>
    public void PlayBurst()
    {
        PlayAnimation(BurstAnim);
    }

    /// <summary>伤害结算后飞回当前盘旋位，抵达后切回 fly 盘旋循环。</summary>
    public void BeginReturn(float duration = 0.16f)
    {
        KillMoveTween();
        Vector2 home = GetHoverBasePosition();
        if (!IsInsideTree())
        {
            GlobalPosition = home;
            _dashing = false;
            PlayAnimation(FlyAnim);
            return;
        }

        _moveTween = CreateTween();
        _moveTween.TweenProperty(this, "global_position", home, Mathf.Max(0.03f, duration))
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _moveTween.Finished += () =>
        {
            _dashing = false;
            PlayAnimation(FlyAnim);
        };
    }

    private void OnAnimationFinished()
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
        {
            return;
        }

        // 召唤展开动画播完后自动切 fly 盘旋循环。
        if (string.Equals(_sprite.Animation, SpawnAnim, StringComparison.Ordinal))
        {
            PlayAnimation(FlyAnim);
        }
    }

    private void PlayAnimation(string animName)
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
        {
            return;
        }

        SpriteFrames? frames = _sprite.SpriteFrames;
        StringName key = new(animName);
        if (frames == null || !frames.HasAnimation(key))
        {
            return;
        }

        _sprite.Stop();
        _sprite.Animation = key;
        _sprite.Frame = 0;
        _sprite.FrameProgress = 0f;
        _sprite.Play(key);
    }

    /// <summary>按索引动态生成悬停偏移：前 4 只沿用原槽位，其余按 6 列错落网格向上排布避免重叠。</summary>
    private static Vector2 GetSlotOffset(int slotIndex)
    {
        if (slotIndex < SlotOffsets.Length)
        {
            return SlotOffsets[slotIndex];
        }

        int extra = slotIndex - SlotOffsets.Length;
        const int columns = 6;
        int col = extra % columns;
        int row = extra / columns;
        float x = 40f + col * 52f + (row % 2 == 0 ? 0f : 26f);
        float y = -250f - row * 44f;
        return new Vector2(x, y);
    }

    private Vector2 GetHoverBasePosition()
    {
        Vector2? center = HornetCombatVfx.GetCreatureCenter(_ownerCreature);
        Vector2 slotOffset = GetSlotOffset(_slotIndex);
        return center.HasValue ? center.Value + slotOffset : GlobalPosition;
    }

    private void UpdateHoverPosition(float time)
    {
        Vector2? center = HornetCombatVfx.GetCreatureCenter(_ownerCreature);
        if (!center.HasValue)
        {
            return;
        }

        Vector2 slotOffset = GetSlotOffset(_slotIndex);
        float phase = PhaseOffsets[_slotIndex % PhaseOffsets.Length] + _slotIndex * 0.37f;
        float bob = Mathf.Sin(time * 2.4f) * 7f;
        float sway = Mathf.Cos(time * 1.7f + phase) * 5f;
        GlobalPosition = center.Value + slotOffset + new Vector2(sway, bob);
    }

    private void KillMoveTween()
    {
        try
        {
            _moveTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 已随节点释放或自然结束，忽略
        }

        _moveTween = null;
    }
}
