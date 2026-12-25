using Godot;
using SilksongMod.Assets;

namespace SilksongMod.Cards;

/// <summary>
/// 收割者纹章专属 `[收割者]攻击`：1 费，攻击，带【织针】，造成 6(9) 点伤害（产 1 丝）；
/// 专属演出：0.08s 前冲到位后播放 7 帧收割镰上挑斩（18 FPS）+ 敌人身上 1.45× 提亮大镰弧刀光
/// + crest_reaper_slash.ogg。
/// </summary>
public sealed class HornetReaperAttack : HornetCrestAttackCard
{
    private static readonly Color ReaperVfxTint = new(1.25f, 1.25f, 1.25f, 1f);

    public HornetReaperAttack()
        : base("silksong_mod_card_hornet_reaper_attack")
    {
    }

    protected override string SlashAnimName => "crest_reaper_slash";

    protected override string? SlashVfxName => "crest_reaper_slash_vfx";

    protected override float SlashBodyFps => 18f;

    protected override float SlashVfxFps => 12f;

    protected override float SlashVfxScale => 1.45f;

    protected override Color? SlashVfxTint => ReaperVfxTint;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestReaperSlashSfx;
}
