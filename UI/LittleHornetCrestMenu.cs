using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Ui.Shell;
using STS2RitsuLib.Ui.Toast;

namespace SilksongMod.UI;

/// <summary>
/// 「大黄蜂遗物」非战斗右键菜单：「纹章切换与四色插槽管理」。
/// - 使用 RitsuLib 的主题模态弹窗 <see cref="RitsuModalHost.OpenCustom"/>，自带遮罩、焦点捕获与 Esc/点击遮罩关闭，
///   确保任何情况下都能干净退出、不锁死游戏输入；
/// - 支持在当前持有的纹章之间切换（切到不同纹章时自动卸下旧纹章全部槽位并解除【佩戴】），
///   以及重新装卸当前纹章（点击当前纹章即刷新管理界面）；
/// - 仅持有 1 个纹章时仍正常打开并提示「暂无其他纹章可切换」；
/// - 当前牌组尚无四色正式牌时优雅展示全部已解锁/锁定槽位与「暂无可装备的对应颜色卡牌」；
/// - 战斗与事件战斗中严格禁止打开（由遗物右键筛选与调用方双重拦截）。
/// </summary>
public static class LittleHornetCrestMenu
{
    private const string LocTable = "relics";
    private const string KeyPrefix = "SILKSONG_MOD_UI_CREST_MENU.";

    public static void ShowCombatBlockedToast()
    {
        try
        {
            RitsuToastService.ShowWarning(
                Loc("combat_blocked_body"),
                Loc("combat_blocked_title"));
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 显示纹章菜单战斗禁用提示失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>打开纹章切换与四色插槽管理弹窗（仅本地玩家、非战斗时间）。</summary>
    public static void Open(Player? player)
    {
        if (player == null || !LittleHornetRules.IsLittleHornetPlayer(player))
        {
            return;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            ShowCombatBlockedToast();
            return;
        }

        Node? parent = (Node?)NRun.Instance?.GlobalUi ?? (Node?)NRun.Instance ?? (Node?)NGame.Instance;
        if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
        {
            return;
        }

        Viewport? viewport = parent.GetViewport();
        if (viewport == null || RitsuModalHost.HasActiveModal(viewport))
        {
            return;
        }

        try
        {
            LittleHornetCrestRules.SyncPlayerCrestState(player);
            var options = new RitsuModalOptions
            {
                Title = Loc("title"),
                MinimumContentSize = new Vector2(560f, 0f),
                DismissOnEscape = true,
                DismissOnBackdropClick = true,
            };

            RitsuModalHost.OpenCustom(parent, options, (VBoxContainer content, RitsuModalDialog dialog) =>
            {
                ScrollContainer scroll = new()
                {
                    CustomMinimumSize = new Vector2(540f, 560f),
                    SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                };
                content.AddChild(scroll);

                VBoxContainer root = new()
                {
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                };
                scroll.AddChild(root);

                PopulateMenu(root, dialog, player);

                Button closeButton = new()
                {
                    Text = Loc("close"),
                    CustomMinimumSize = new Vector2(0f, 38f),
                };
                closeButton.Pressed += () => dialog.Close();
                content.AddChild(closeButton);
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 打开纹章菜单失败（不影响游戏流程）: {ex}");
        }
    }

    private static void PopulateMenu(VBoxContainer root, RitsuModalDialog dialog, Player player)
    {
        foreach (Node child in root.GetChildren().ToList())
        {
            root.RemoveChild(child);
            child.QueueFree();
        }

        // 每次重建前都做一次状态同步（确保激活纹章的【佩戴】与灰态正确）。
        LittleHornetCrestRules.SyncPlayerCrestState(player);

        LittleHornetStarterRelic? starter = player.GetRelic<LittleHornetStarterRelic>();
        List<LittleHornetCrestRelic> crests = player.Relics.OfType<LittleHornetCrestRelic>().ToList();
        Type activeType = starter != null ? starter.ActiveCrestType : typeof(HunterCrest);
        LittleHornetCrestRelic? activeCrest = crests.FirstOrDefault(c => c.GetType() == activeType)
                                        ?? crests.FirstOrDefault();

        // ===== 纹章切换区 =====
        AddHeader(root, Loc("section_switch"));
        if (crests.Count <= 1)
        {
            AddText(root, Loc("no_other_crest"), dim: true);
        }

        foreach (LittleHornetCrestRelic crest in crests)
        {
            bool isActive = ReferenceEquals(crest, activeCrest);
            string crestTitle = crest.Title.GetFormattedText();
            string buttonText = isActive
                ? $"{crestTitle} → {crestTitle}{Loc("current_tag")}"
                : $"{Loc("switch_to_prefix")}{crestTitle}";
            AddButton(root, buttonText, () =>
            {
                if (!isActive && starter != null)
                {
                    starter.TrySwitchActiveCrest(player, crest);
                }
                else
                {
                    // 当前纹章 → 当前纹章：保持槽位不变，仅刷新管理界面。
                    LittleHornetCrestRules.SyncPlayerCrestState(player);
                }

                PopulateMenu(root, dialog, player);
            });
        }

        // ===== 当前纹章四色插槽区 =====
        if (activeCrest == null)
        {
            AddText(root, Loc("no_active_crest"), dim: true);
            AddCloseButton(root, dialog);
            return;
        }

        string activeTitle = activeCrest.Title.GetFormattedText();
        AddHeader(root, $"{Loc("section_current_prefix")}{activeTitle}");
        AddText(root, $"{Loc("reconfig_hint_prefix")}{activeTitle} → {activeTitle}）", dim: true);

        foreach (LittleHornetCrestSlotColor color in LittleHornetCrestRules.SlotColors)
        {
            int total = activeCrest.GetTotalSlots(color);
            int unlocked = activeCrest.GetUnlockedCount(color);
            AddLabel(root, $"{ColorName(color)}（{Loc("unlocked_prefix")}{unlocked}/{total}）");

            List<CardModel> candidates = GetEquippableCards(player, activeCrest, color);
            bool hasEmptyUnlockedSlot = false;
            for (int slot = 0; slot < total; slot++)
            {
                if (slot >= unlocked)
                {
                    AddText(root, $"    {slot + 1}. [{Loc("slot_locked")}]", dim: true);
                    continue;
                }

                string? equippedId = activeCrest.GetEquippedCardId(color, slot);
                if (!string.IsNullOrEmpty(equippedId))
                {
                    string cardTitle = ResolveCardTitle(player, equippedId);
                    AddText(root, $"    {slot + 1}. {Loc("slot_equipped_prefix")}{cardTitle}");
                    int slotIndex = slot;
                    AddButton(root, $"    {Loc("unequip")}（{cardTitle}）", () =>
                    {
                        activeCrest.TryUnequipSlot(player, color, slotIndex);
                        PopulateMenu(root, dialog, player);
                    });
                    continue;
                }

                hasEmptyUnlockedSlot = true;
                AddText(root, $"    {slot + 1}. {Loc("slot_empty")}", dim: true);
            }

            if (hasEmptyUnlockedSlot)
            {
                if (candidates.Count == 0)
                {
                    AddText(root, $"    {Loc("no_equippable")}", dim: true);
                }
                else
                {
                    foreach (CardModel card in candidates)
                    {
                        CardModel candidate = card;
                        LittleHornetCrestSlotColor targetColor = color;
                        AddButton(root, $"    {Loc("equip_prefix")}{candidate.Title}", () =>
                        {
                            activeCrest.TryEquipCard(player, targetColor, candidate);
                            PopulateMenu(root, dialog, player);
                        });
                    }
                }
            }
        }

        AddCloseButton(root, dialog);

        List<Control> focusOrder = root.GetChildren().OfType<Button>().Cast<Control>().ToList();
        if (focusOrder.Count > 0)
        {
            dialog.WireFocusOrder(focusOrder);
        }
    }

    private static void AddCloseButton(VBoxContainer root, RitsuModalDialog dialog)
    {
        AddButton(root, Loc("close"), () => dialog.Close());
    }

    private static List<CardModel> GetEquippableCards(Player player, LittleHornetCrestRelic crest, LittleHornetCrestSlotColor color)
    {
        List<CardModel> result = [];
        foreach (CardModel card in player.Deck.Cards)
        {
            if (card == null || !LittleHornetCrestRules.IsCardColor(card, color))
            {
                continue;
            }

            if (crest.IsCardEquipped(card.Id.Entry))
            {
                continue;
            }

            result.Add(card);
        }

        return result;
    }

    private static string ResolveCardTitle(Player player, string cardIdEntry)
    {
        foreach (CardModel card in player.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardIdEntry, StringComparison.Ordinal))
            {
                return card.Title;
            }
        }

        return cardIdEntry;
    }

    private static string ColorName(LittleHornetCrestSlotColor color)
    {
        return color switch
        {
            LittleHornetCrestSlotColor.White => Loc("color_white"),
            LittleHornetCrestSlotColor.Red => Loc("color_red"),
            LittleHornetCrestSlotColor.Blue => Loc("color_blue"),
            LittleHornetCrestSlotColor.Yellow => Loc("color_yellow"),
            _ => color.ToString(),
        };
    }

    private static void AddHeader(VBoxContainer root, string text)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0f, 32f),
        };
        root.AddChild(label);
    }

    private static void AddLabel(VBoxContainer root, string text)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        root.AddChild(label);
    }

    private static void AddText(VBoxContainer root, string text, bool dim = false)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        if (dim)
        {
            label.Modulate = new Color(0.78f, 0.78f, 0.78f, 1f);
        }

        root.AddChild(label);
    }

    private static Button AddButton(VBoxContainer root, string text, Action onPressed)
    {
        Button button = new()
        {
            Text = text,
            CustomMinimumSize = new Vector2(0f, 34f),
        };
        button.Pressed += onPressed;
        root.AddChild(button);
        return button;
    }

    private static string Loc(string suffix)
    {
        try
        {
            string? text = new LocString(LocTable, KeyPrefix + suffix).GetFormattedText();
            return string.IsNullOrEmpty(text) ? KeyPrefix + suffix : text;
        }
        catch (Exception)
        {
            return KeyPrefix + suffix;
        }
    }
}
