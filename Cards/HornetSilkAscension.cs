using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「灵丝升腾」：普通，1 费，技能，自身；
/// 获得 3(4) 点灵丝并抽 2 张牌；若打出瞬间灵丝已满，改为获得 2 点能量（仍抽 2 张牌）。
/// </summary>
public sealed class HornetSilkAscension : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_silk_ascension";
    private const string BindAnimName = "hunter_bind";
    private const string SilkVar = "Silk";

    public HornetSilkAscension()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(SilkVar, 3m),
        new CardsVar(2),
        new EnergyVar(2)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            BindAnimName,
            null,
            SilksongAssetPaths.HunterBindSfx,
            sfxGainOffsetDb: -3f);

        bool isSilkFull = SilkResource.GetSilk(base.Owner) >= SilkResource.GetMaxSilk(base.Owner);
        if (isSilkFull)
        {
            await PlayerCmd.GainEnergy(base.DynamicVars.Energy.BaseValue, base.Owner);
        }
        else
        {
            await SilkResource.GainSilk(
                base.Owner,
                (int)base.DynamicVars[SilkVar].BaseValue,
                this);
        }

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[SilkVar].UpgradeValueBy(1m);
    }
}
