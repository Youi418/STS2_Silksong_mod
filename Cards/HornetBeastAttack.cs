using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 野兽纹章专属 `[野兽]攻击`：1 费，攻击，带【织针】，造成 6(9) 点伤害（产 1 丝）；
/// 专属演出：0.08s 前冲到位后播放 5 帧猛兽俯身前扑（20 FPS）+ 敌人身上三爪撕裂刀光
/// （普通为凌厉白三爪 1.40×；持有【野兽缚丝】<see cref="HornetBeastBindPower"/> 时自动切换为猩红狂暴三爪 1.45×）
/// + crest_beast_slash.ogg。
/// </summary>
public sealed class HornetBeastAttack : HornetCrestAttackCard
{
    private const string NormalVfxName = "crest_beast_slash_vfx";
    private const string RageVfxName = "crest_beast_rage_slash_vfx";
    private const float NormalVfxScale = 1.40f;
    private const float RageVfxScale = 1.45f;

    public HornetBeastAttack()
        : base("silksong_mod_card_hornet_beast_attack")
    {
    }

    private bool IsBeastBindActive =>
        base.IsMutable && base.Owner?.Creature?.GetPower<HornetBeastBindPower>() != null;

    protected override string SlashAnimName => "crest_beast_slash";

    protected override string? SlashVfxName => IsBeastBindActive ? RageVfxName : NormalVfxName;

    protected override float SlashBodyFps => 20f;

    protected override float SlashVfxFps => 13f;

    protected override float SlashVfxScale => IsBeastBindActive ? RageVfxScale : NormalVfxScale;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestBeastSlashSfx;
}
