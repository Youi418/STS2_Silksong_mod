using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace SilksongMod.Characters;

/// <summary>
/// 大黄蜂战斗视觉根节点脚本（非 Spine 路线）。
/// %Visuals/SpriteRoot 作为本体 AnimatedSprite2D 与 %WeaponVfx 的共用容器统一做水平镜像：
/// 《丝之歌》原始序列帧默认朝左，因此 facingRight=true 时容器 scale.x = -1 实现默认朝右；
/// %Bounds、%CenterPos、%IntentPos 均位于该容器之外，不受镜像影响。
/// </summary>
public partial class HornetCreatureVisuals : NCreatureVisuals
{
    private const string SpriteRootPath = "Visuals/SpriteRoot";
    private const string BodySpritePath = SpriteRootPath + "/AnimatedSprite2D";

    private bool _facingRight = true;
    private Node2D? _spriteRoot;

    /// <summary>本体序列帧节点（节点名固定为 AnimatedSprite2D，便于 RitsuLib 后端自动发现）。</summary>
    public AnimatedSprite2D? BodySprite => GetNodeOrNull<AnimatedSprite2D>(BodySpritePath);

    /// <summary>预留的独立武器/刀光特效层（暂空），与本体同处 %SpriteRoot 下，会随朝向同步翻转。</summary>
    public AnimatedSprite2D? WeaponVfx => GetNodeOrNull<AnimatedSprite2D>("%WeaponVfx");

    /// <summary>当前是否朝右（默认 true，面向战场右侧敌人）。</summary>
    public bool FacingRight => _facingRight;

    public override void _Ready()
    {
        base._Ready();
        SetFacingRight(true);
    }

    /// <summary>
    /// 设置大黄蜂朝向：true 朝右（默认，面朝右侧敌人），false 朝左（背对右侧敌人）。
    /// 仅翻转同时承载本体与 %WeaponVfx 的容器 %SpriteRoot，不触碰 %Bounds / %CenterPos / %IntentPos；
    /// 子节点 position.x 已抵消序列帧画布中心偏移，翻转后双脚中心仍稳定落在 x = 0。
    /// 预留给后续六身位自动转向系统调用。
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
