using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using SilksongMod.Mechanics;
using SilksongMod.UI;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【忆境纪念盒 · 商店常驻购买入口】：
/// 反编译核实 <see cref="NMerchantInventory"/> 在 <c>_Ready</c> 中缓存 <c>%SlotsContainer</c> 与
/// <c>%MerchantCardRemoval</c>，且 <c>Inventory</c> 为 <see cref="MerchantInventory"/> 并公开 <c>Player</c>。
/// 在 <see cref="NMerchantInventory.Initialize"/> 与 <see cref="NMerchantInventory.Open"/> 之后，
/// 为该场景内的本地大黄蜂玩家在 <c>%SlotsContainer</c> 上挂载一个命名为
/// <see cref="HornetMemoryLocketShopButton.NodeName"/> 的常驻购买按钮（防重复创建），
/// 放置在删牌大按钮 <c>%MerchantCardRemoval</c> 正下方空闲地毯区域；
/// 按钮自身监听玩家 <c>GoldChanged</c> 并在退出场景树时自动退订。
/// </summary>
public sealed class HornetMerchantShopPatch : IPatchMethod
{
    public static string PatchId => "hornet_merchant_shop_memory_locket_button";

    public static bool IsCritical => false;

    public static string Description =>
        "Attach a persistent Memory Locket purchase button to NMerchantInventory for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(NMerchantInventory),
                nameof(NMerchantInventory.Initialize),
                [typeof(MerchantInventory), typeof(MerchantDialogueSet)]),
            new ModPatchTarget(typeof(NMerchantInventory), nameof(NMerchantInventory.Open)),
            // 原版每次购买/界面变化都会重算焦点邻居，UpdateNavigation 之后重新贴回按钮焦点链以防被覆盖。
            new ModPatchTarget(typeof(NMerchantInventory), "UpdateNavigation")
        ];
    }

    public static void Postfix(NMerchantInventory __instance)
    {
        try
        {
            if (__instance == null || !GodotObject.IsInstanceValid(__instance))
            {
                return;
            }

            MerchantInventory? inventory = __instance.Inventory;
            Player? player = inventory?.Player;
            if (inventory == null
                || player == null
                || inventory.IsBlitzShop
                || !LocalContext.IsMe(player)
                || !HornetCrestRules.IsHornetPlayer(player))
            {
                return;
            }

            Control? slotsContainer = __instance.GetNodeOrNull<Control>("%SlotsContainer");
            if (slotsContainer == null || !GodotObject.IsInstanceValid(slotsContainer))
            {
                return;
            }

            Control? cardRemoval = __instance.GetNodeOrNull<Control>("%MerchantCardRemoval");
            HornetMemoryLocketShopButton? button =
                slotsContainer.GetNodeOrNull<HornetMemoryLocketShopButton>(HornetMemoryLocketShopButton.NodeName);
            if (button == null)
            {
                button = new HornetMemoryLocketShopButton
                {
                    Name = HornetMemoryLocketShopButton.NodeName,
                };
                slotsContainer.AddChild(button);

                Vector2 position = cardRemoval != null
                                   && GodotObject.IsInstanceValid(cardRemoval)
                                   && cardRemoval.Size.Y > 0f
                    ? new Vector2(
                        cardRemoval.Position.X + (cardRemoval.Size.X - HornetMemoryLocketShopButton.ButtonSize.X) * 0.5f,
                        cardRemoval.Position.Y + cardRemoval.Size.Y + 8f)
                    : new Vector2(1335f, 856f);
                button.Position = position;
                button.Size = HornetMemoryLocketShopButton.ButtonSize;
            }

            button.Initialize(player);
            ApplyFocusChain(slotsContainer, button, cardRemoval);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 挂载商店忆境纪念盒购买按钮失败（不影响商店流程）: {ex}");
        }
    }

    /// <summary>
    /// 手柄焦点链：纪念盒按钮与上方原版删牌按钮双向互连，左侧连接最近的商品 / 药水 / 遗物槽位，
    /// 无左邻时回指自身，防止手柄焦点从商店 UI 逃逸。
    /// </summary>
    private static void ApplyFocusChain(
        Control slotsContainer,
        HornetMemoryLocketShopButton button,
        Control? cardRemoval)
    {
        if (slotsContainer == null
            || button == null
            || !GodotObject.IsInstanceValid(slotsContainer)
            || !GodotObject.IsInstanceValid(button)
            || !slotsContainer.IsInsideTree()
            || !button.IsInsideTree())
        {
            return;
        }

        if (cardRemoval != null
            && GodotObject.IsInstanceValid(cardRemoval)
            && cardRemoval.IsInsideTree()
            && cardRemoval != button)
        {
            button.FocusNeighborTop = button.GetPathTo(cardRemoval);
            cardRemoval.FocusNeighborBottom = cardRemoval.GetPathTo(button);
        }

        Control? leftNeighbor = FindNearestLeftSlot(slotsContainer, button, cardRemoval);
        button.FocusNeighborLeft = leftNeighbor != null && leftNeighbor.IsInsideTree()
            ? button.GetPathTo(leftNeighbor)
            : button.GetPathTo(button);
        button.FocusNeighborRight = button.GetPathTo(button);
        button.FocusNeighborBottom = button.GetPathTo(button);
    }

    private static Control? FindNearestLeftSlot(
        Control slotsContainer,
        HornetMemoryLocketShopButton button,
        Control? cardRemoval)
    {
        List<NMerchantSlot> candidates = [];
        CollectMerchantSlots(slotsContainer, candidates);
        Vector2 buttonCenter = button.GetGlobalRect().GetCenter();

        NMerchantSlot? best = null;
        float bestDistanceSq = float.MaxValue;
        foreach (NMerchantSlot slot in candidates)
        {
            if (slot == null
                || ReferenceEquals(slot, cardRemoval)
                || !GodotObject.IsInstanceValid(slot)
                || !slot.IsInsideTree()
                || !slot.IsVisibleInTree()
                || slot.FocusMode == Control.FocusModeEnum.None)
            {
                continue;
            }

            Vector2 center = slot.GetGlobalRect().GetCenter();
            float dx = buttonCenter.X - center.X;
            if (dx <= 8f)
            {
                continue;
            }

            float dy = center.Y - buttonCenter.Y;
            float distanceSq = dx * dx + dy * dy;
            if (distanceSq < bestDistanceSq)
            {
                bestDistanceSq = distanceSq;
                best = slot;
            }
        }

        return best;
    }

    private static void CollectMerchantSlots(Node parent, List<NMerchantSlot> results)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is NMerchantSlot slot)
            {
                results.Add(slot);
            }

            CollectMerchantSlots(child, results);
        }
    }
}
