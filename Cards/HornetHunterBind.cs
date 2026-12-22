using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属 `[猎手]缚丝`：0 费 / 6 丝，技能；
/// 不可删除、不可变形、不可插入白槽（<see cref="IHornetLockedDeckCard"/>，且未实现 <see cref="IHornetSlotCard"/>）；
/// 效果与表现统一由 <see cref="HornetCrestBindCard"/> 提供。
/// </summary>
public sealed class HornetHunterBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    public HornetHunterBind()
        : base("silksong_mod_card_hornet_hunter_bind")
    {
    }
}
