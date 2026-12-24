using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【护佑钟】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 层数 = 每次缚丝额外获得的格挡 10(14)；
/// - 监听统一【缚丝】后置总线 <see cref="IHornetBindExecutedListener"/>：每次缚丝结算完毕后，
///   额外获得等同于层数的格挡，并用确定性 <c>RunState.Rng.CombatCardSelection</c> 从自身当前
///   <see cref="PowerType.Debuff"/> 中随机挑选 1 个清除 1 层（Counter 减 1 层、Single 直接移除）；
/// - 触发时在大黄蜂身上播放原版 Additive 金钟护盾 VFX（<c>bell_bind_appear</c>，4 帧 @20 FPS）
///   与 <c>tool_warding_bell.ogg</c>。
/// </summary>
public sealed class HornetWardingBellPower : ModPowerTemplate, IHornetBindExecutedListener
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWardingBellPowerIcon(),
            SilksongAssetPaths.VanillaHornetWardingBellPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWardingBellPowerIcon(),
            SilksongAssetPaths.VanillaHornetWardingBellPowerIconPlaceholder));

    public async Task OnHornetBindExecutedAsync(
        PlayerChoiceContext choiceContext,
        Player owner,
        CardModel? bindCard)
    {
        Creature? self = base.Owner;
        if (self == null || self.IsDead || owner == null || owner.Creature != self || Amount <= 0)
        {
            return;
        }

        await CreatureCmd.GainBlock(self, Amount, ValueProp.Unpowered, null);

        // 确定性随机清除自身 1 层负面状态（Counter 减 1 层，Single 直接移除）。
        await ClearOneRandomDebuffAsync(self, owner);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolWardingBellSfx);
        Vector2? center = HornetCombatVfx.GetCreatureCenter(self);
        if (center.HasValue)
        {
            HornetCombatVfx.PlayBellBindAppear(center.Value);
        }
    }

    private static async Task ClearOneRandomDebuffAsync(Creature self, Player owner)
    {
        IReadOnlyList<PowerModel> powers = self.Powers;
        if (powers == null || powers.Count == 0)
        {
            return;
        }

        List<PowerModel> debuffs = [];
        for (int i = 0; i < powers.Count; i++)
        {
            PowerModel? power = powers[i];
            if (power != null && power.Type == PowerType.Debuff && power.Amount > 0)
            {
                debuffs.Add(power);
            }
        }

        if (debuffs.Count == 0)
        {
            return;
        }

        PowerModel? picked = owner.RunState.Rng.CombatCardSelection.NextItem(debuffs);
        if (picked == null)
        {
            return;
        }

        if (picked.StackType == PowerStackType.Single)
        {
            await PowerCmd.Remove(picked);
        }
        else
        {
            await PowerCmd.Decrement(picked);
        }
    }
}
