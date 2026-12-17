#nullable enable
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// The label maker, used like Home &amp; Harbor's link tool: while it's held, every cabinet, shelf and locker in the sub
    /// is outlined, and the one under the cursor pulses (blue in reach, red too far). Aim and click one, and a small list of
    /// storage labels opens next to the cursor, without opening the cabinet's inventory. Ticking a label adds that tag to the
    /// cabinet, so bots tidying up (and the janitor) put the matching items there; unticking peels it off. Labels the cabinet
    /// came with can't be removed (the game always puts a prefab's own tags back).
    ///
    /// In multiplayer the client sends each change to the server (a component event, like the link tool's links), which checks
    /// it, changes the cabinet's Tags property and sends that to everyone. Tags are saved with the outpost or sub.
    ///
    /// The client side only uses the game's GUI components and highlight flags, nothing that needs MonoGame types, so one
    /// client assembly keeps working on every platform.
    /// </summary>
    public sealed partial class LabelMaker : ItemComponent, IClientSerializable
    {
        /// <summary>How far from the user (in pixels, 100 = 1 m) a cabinet can be labeled.</summary>
        private const float MaxLabelDistance = 500.0f;
        /// <summary>The server allows a little more, for lag and the cabinet's size.</summary>
        private const float ServerDistanceSlack = 150.0f;

        private readonly struct LabelEventData : IEventData
        {
            public readonly ushort StorageId;
            public readonly Identifier Tag;
            public readonly bool Add;

            public LabelEventData(ushort storageId, Identifier tag, bool add)
            {
                StorageId = storageId;
                Tag = tag;
                Add = add;
            }
        }

        public LabelMaker(Item item, ContentXElement element) : base(item, element)
        {
            DrawHudWhenEquipped = true;
            //Update runs every frame on the client, for the hover highlight
            IsActive = true;
        }

        /// <summary>Can this character, holding this label maker, label that storage?</summary>
        private bool CanLabel(Character? character, Item storage, float slack = 0.0f)
        {
            if (character == null || character.Removed || character.IsIncapacitated) { return false; }
            if (!character.HasEquippedItem(item)) { return false; }
            if (!StorageLabels.IsStorage(storage) || storage.Submarine == null || storage.Submarine != character.Submarine) { return false; }
            if (!storage.HasAccess(character)) { return false; }
            return Vector2.Distance(character.WorldPosition, storage.WorldPosition) <= MaxLabelDistance + slack;
        }

#if SERVER
        public void ServerEventRead(IReadMessage msg, Client c)
        {
            ushort storageId = msg.ReadUInt16();
            Identifier tag = msg.ReadIdentifier();
            bool add = msg.ReadBoolean();

            if (c.Character == null || Entity.FindEntityByID(storageId) is not Item storage) { return; }
            //the sender has to be holding this label maker, close enough to the storage
            if (!CanLabel(c.Character, storage, ServerDistanceSlack)) { return; }
            if (!StorageLabels.Apply(storage, tag, add)) { return; }

            GameServer.Log($"{GameServer.CharacterLogName(c.Character)} {(add ? "labeled" : "removed the label")} " +
                $"\"{StorageLabels.GetName(tag)}\" ({tag}) {(add ? "on" : "from")} {storage.Name}", ServerLog.MessageType.ItemInteraction);
            SyncTags(storage);
        }

        /// <summary>Sends the storage's new Tags to every client, the same way the game syncs an edited item property.</summary>
        private static void SyncTags(Item storage)
        {
            if (!storage.SerializableProperties.TryGetValue(nameof(Item.Tags).ToIdentifier(), out SerializableProperty? property)) { return; }
            JanitorServices.Network.CreateVanillaEntityEvent(storage, new Item.ChangePropertyEventData(property, storage));
        }
#endif

#if CLIENT
        public void ClientEventWrite(IWriteMessage msg, NetEntityEvent.IData? extraData = null)
        {
            var data = ExtractEventData<LabelEventData>(extraData!);
            msg.WriteUInt16(data.StorageId);
            msg.WriteIdentifier(data.Tag);
            msg.WriteBoolean(data.Add);
        }

        private const float UseDelay = 0.2f;
        private const float StorageRefreshInterval = 1.0f;

        /// <summary>The sub's labelable storage, refreshed every second while the label maker is held.</summary>
        private readonly List<Item> storageInSub = new List<Item>();
        private float storageRefreshTimer, useTimer;

        /// <summary>The storage under the cursor, and whether this label maker turned its highlight on (so it only turns off its own).</summary>
        private Item? hovered;
        private bool hoveredHighlightIsOurs;

        private GUIFrame? menu;
        private Item? menuTarget;
        private int menuTagsVersion = -1;
        private Vector2 menuPosition;
        /// <summary>When to redraw the menu after asking the server for a change (in case it refused).</summary>
        private double refreshMenuAt = double.MaxValue;

        private GUITextBlock? cursorTip;
        private string? cursorTipText;

        private Character? Holder => Character.Controlled is Character c && c.HasEquippedItem(item) ? c : null;

        /// <summary>Outlines every labelable cabinet, shelf and locker in the sub while the label maker is held (like the link tool).</summary>
        public override IEnumerable<Item> GetEquippedItemHighlights(Character character)
            => character == Character.Controlled ? storageInSub.Where(s => !s.Removed) : Enumerable.Empty<Item>();

        public override void Update(float deltaTime, Camera cam)
        {
            useTimer -= deltaTime;
            Character? holder = Holder;
            if (holder == null || holder.Submarine == null)
            {
                SetHovered(null);
                CloseMenu();
                storageInSub.Clear();
                return;
            }

            storageRefreshTimer -= deltaTime;
            if (storageRefreshTimer <= 0.0f)
            {
                storageRefreshTimer = StorageRefreshInterval;
                storageInSub.Clear();
                //the shared list (kept for a few seconds) instead of going through every item in the sub again
                storageInSub.AddRange(StorageLabels.GetStorageIn(holder.Submarine));
            }

            //the storage under the cursor (the same hit test as the link tool)
            Item? underCursor = null;
            foreach (Item storage in storageInSub)
            {
                if (storage.Removed) { continue; }
                Rectangle rect = storage.WorldRect;
                rect.Y -= rect.Height;
                if (rect.Contains(holder.CursorWorldPosition))
                {
                    underCursor = storage;
                    break;
                }
            }
            SetHovered(underCursor);
            if (hovered != null && hoveredHighlightIsOurs)
            {
                hovered.HighlightColor = CanLabel(holder, hovered) ? GUIStyle.Blue : GUIStyle.Red;
            }

            //walked away from the cabinet, or it's gone
            if (menuTarget != null && (menuTarget.Removed || !CanLabel(holder, menuTarget, slack: 100.0f)))
            {
                CloseMenu();
            }
        }

        /// <summary>Pulses the storage under the cursor, using the game's own item highlight.</summary>
        private void SetHovered(Item? storage)
        {
            if (storage == hovered) { return; }
            if (hovered != null && hoveredHighlightIsOurs)
            {
                hovered.ExternalHighlight = false;
                hovered.HighlightColor = null;
            }
            hovered = storage;
            //leave alone a highlight something else (a tutorial, a mission) has turned on
            hoveredHighlightIsOurs = storage != null && !storage.ExternalHighlight;
            if (storage != null && hoveredHighlightIsOurs)
            {
                storage.ExternalHighlight = true;
            }
        }

        /// <summary>Aim and click: opens the label list for the storage under the cursor, or closes it when clicking elsewhere.</summary>
        public override bool Use(float deltaTime, Character? character = null)
        {
            if (character == null || character != Character.Controlled) { return false; }
            if (useTimer > 0.0f) { return false; }
            //clicks on the label list itself (or any other GUI) aren't aimed at the world
            if (GUI.MouseOn != null) { return false; }
            useTimer = UseDelay;

            if (hovered == null)
            {
                if (menu != null)
                {
                    CloseMenu();
                    SoundPlayer.PlayUISound(GUISoundType.Decrease);
                }
                return false;
            }
            if (!CanLabel(character, hovered))
            {
                GUI.AddMessage(TextManager.GetWithVariable("janitor.labelmaker.toofar", "[storage]", hovered.Name)
                    .Fallback($"{hovered.Name} is too far away to label."), GUIStyle.Red, lifeTime: 3.0f);
                return false;
            }
            OpenMenu(hovered, PlayerInput.MousePosition);
            SoundPlayer.PlayUISound(GUISoundType.Select);
            return false;
        }

        /// <summary>
        /// The game adds the GUI of equipped items with DrawHudWhenEquipped every frame: the label list (while open) and a short
        /// hint next to the cursor while aiming or pointing at a cabinet. Neither is <see cref="ItemComponent.GuiFrame"/>, so the
        /// game's HUD layout leaves them where they are.
        /// </summary>
        public override void AddToGUIUpdateList(int order = 0)
        {
            base.AddToGUIUpdateList(order);
            Character? holder = Holder;
            if (holder == null) { return; }

            if (menuTarget != null)
            {
                if (menu == null || menuTagsVersion != menuTarget.TagsVersion || Timing.TotalTime > refreshMenuAt)
                {
                    CreateMenu(menuTarget);
                }
                menu?.AddToGUIUpdateList(order: order + 1);
            }

            string? tip = GetCursorTip(holder);
            if (tip != null && GUI.MouseOn == null)
            {
                cursorTip ??= new GUITextBlock(new RectTransform(new Point(GUI.IntScale(360), GUI.IntScale(24)), GUI.Canvas), "",
                    font: GUIStyle.SmallFont, textColor: GUIStyle.TextColorNormal, color: Color.Black * 0.7f, style: null)
                { Padding = new Vector4(GUI.IntScale(4)) };
                if (cursorTipText != tip)
                {
                    cursorTipText = tip;
                    cursorTip.Text = tip;
                    Vector2 size = GUIStyle.SmallFont.MeasureString(tip);
                    cursorTip.RectTransform.NonScaledSize = new Point(
                        (int)(size.X + cursorTip.Padding.X + cursorTip.Padding.Z) + 4,
                        (int)(size.Y + cursorTip.Padding.Y + cursorTip.Padding.W) + 2);
                }
                cursorTip.RectTransform.AbsoluteOffset = (PlayerInput.MousePosition + new Vector2(GUI.IntScale(20), GUI.IntScale(8))).ToPoint();
                cursorTip.AddToGUIUpdateList(order: order + 1);
            }
        }

        /// <summary>
        /// What the hint next to the cursor says, worded like the link tool's ("Hold [Aim] and press [Shoot]", with the player's
        /// own keys): the label maker only works while aiming, so a plain "click" had players clicking without aiming.
        /// Pointing at a cabinet: its labels and how to change them; otherwise, while held: how to use the label maker.
        /// </summary>
        private string? GetCursorTip(Character holder)
        {
            //built again only when something it shows changes (it's asked for every frame)
            var key = (hovered, hovered?.TagsVersion ?? -1, hovered != null && CanLabel(holder, hovered), holder.IsKeyDown(InputType.Aim), menuTarget);
            if (cursorTipKey.Equals(key)) { return cachedTip; }
            cursorTipKey = key;
            cachedTip = BuildCursorTip(holder, key.Item3, key.Item4);
            return cachedTip;
        }

        private (Item?, int, bool, bool, Item?) cursorTipKey = (null, -2, false, false, null);
        private string? cachedTip;

        private string? BuildCursorTip(Character holder, bool canLabel, bool aiming)
        {
            if (hovered != null && hovered != menuTarget)
            {
                var labels = CurrentLabels(hovered).Select(StorageLabels.GetName).ToList();
                string labelText = labels.Any() ? string.Join(", ", labels)
                    : TextManager.Get("janitor.labelmaker.nolabels").Fallback("no labels").Value;
                string action = !canLabel
                    ? TextManager.Get("janitor.labelmaker.getcloser").Fallback("Too far away to label").Value
                    : aiming
                        ? WithKeys("janitor.labelmaker.presstolabel", "Press [[Shoot]] to change the labels")
                        : WithKeys("janitor.labelmaker.clicktolabel", "Hold [[Aim]] and press [[Shoot]] to change the labels");
                return $"{hovered.Name}: {labelText}\n{action}";
            }
            if (menuTarget == null)
            {
                return WithKeys("janitor.labelmaker.tip", "Hold [[Aim]] and press [[Shoot]] on a cabinet, shelf or locker to label it");
            }
            return null;
        }

        /// <summary>A text with [Aim]/[Shoot] replaced by the keys the player has bound to them, as in the link tool's tip.</summary>
        private static string WithKeys(string textId, string fallback)
            => TextManager.ParseInputTypes(TextManager.Get(textId).Fallback(fallback)).Value;

        private void OpenMenu(Item storage, Vector2 screenPosition)
        {
            menuTarget = storage;
            menuPosition = screenPosition;
            menu = null;
        }

        private void CloseMenu()
        {
            menuTarget = null;
            menu = null;
            refreshMenuAt = double.MaxValue;
        }

        private void CreateMenu(Item storage)
        {
            menuTagsVersion = storage.TagsVersion;
            refreshMenuAt = double.MaxValue;

            var current = CurrentLabels(storage).ToHashSet();
            //unloading first, then the labels on offer, then any other label the storage has (built in, or from an outpost module)
            var entries = new[] { StorageLabels.UnloadTag }
                .Concat(StorageLabels.Offered.Select(l => l.Tag).Where(t => StorageLabels.PreferredTags.Contains(t)))
                .Concat(current.Where(t => t != StorageLabels.UnloadTag && StorageLabels.Offered.All(l => l.Tag != t)))
                .Distinct()
                .ToList();

            int rowHeight = GUI.IntScale(26);
            int width = GUI.IntScale(300);
            int headerHeight = GUI.IntScale(34);
            int listHeight = System.Math.Min(entries.Count * rowHeight + GUI.IntScale(6), (int)(GameMain.GraphicsHeight * 0.55f));
            int height = headerHeight + listHeight + GUI.IntScale(16);

            //next to the cursor, kept on screen
            int x = (int)System.Math.Clamp(menuPosition.X + GUI.IntScale(24), 0, GameMain.GraphicsWidth - width);
            int y = (int)System.Math.Clamp(menuPosition.Y - height / 2.0f, 0, GameMain.GraphicsHeight - height);
            menu = new GUIFrame(new RectTransform(new Point(width, height), GUI.Canvas) { AbsoluteOffset = new Point(x, y) });

            var layout = new GUILayoutGroup(new RectTransform(new Point(width - GUI.IntScale(16), height - GUI.IntScale(12)), menu.RectTransform, Anchor.Center))
            {
                Stretch = true,
                AbsoluteSpacing = GUI.IntScale(4)
            };
            var header = new GUILayoutGroup(new RectTransform(new Point(layout.Rect.Width, headerHeight), layout.RectTransform), isHorizontal: true)
            {
                Stretch = true
            };
            new GUITextBlock(new RectTransform(new Vector2(0.88f, 1.0f), header.RectTransform),
                TextManager.GetWithVariable("janitor.labelmaker.title", "[storage]", storage.Name).Fallback($"Labels: {storage.Name}"),
                font: GUIStyle.SubHeadingFont, wrap: false)
            {
                ToolTip = TextManager.Get("janitor.labelmaker.hint")
                    .Fallback("Bots tidying up, and the janitor, put items with a ticked label in here. Hover over a label to see what goes under it. \"To Sorting\" has the janitor empty it and put everything away.")
            };
            new GUIButton(new RectTransform(new Vector2(0.12f, 1.0f), header.RectTransform), "X")
            {
                OnClicked = (_, _) =>
                {
                    CloseMenu();
                    return true;
                }
            };

            var list = new GUIListBox(new RectTransform(new Point(layout.Rect.Width, listHeight), layout.RectTransform));
            foreach (Identifier tag in entries)
            {
                bool builtIn = StorageLabels.IsBuiltIn(storage, tag);
                string name = StorageLabels.GetName(tag);
                if (builtIn)
                {
                    name += " " + TextManager.Get("janitor.labelmaker.builtin").Fallback("(built in)").Value;
                }
                //a short description of what goes under the label; listing the items made the tooltips far too long
                string description = StorageLabels.GetDescription(tag) ?? StorageLabels.DescribeContents(tag, max: 4);
                var tickBox = new GUITickBox(new RectTransform(new Point(list.Content.Rect.Width, rowHeight), list.Content.RectTransform), name, font: GUIStyle.SmallFont)
                {
                    Selected = current.Contains(tag),
                    Enabled = StorageLabels.CanChange(storage, tag, !current.Contains(tag)),
                    ToolTip = string.IsNullOrEmpty(description) ? tag.Value : description
                };
                tickBox.OnSelected = box =>
                {
                    RequestChange(storage, tag, box.Selected);
                    return true;
                };
            }
        }

        /// <summary>The storage's labels as the label maker shows them: the unload mark, then the labels items go by.</summary>
        private static IEnumerable<Identifier> CurrentLabels(Item storage)
        {
            if (StorageLabels.IsUnload(storage)) { yield return StorageLabels.UnloadTag; }
            foreach (Identifier tag in StorageLabels.GetLabels(storage)) { yield return tag; }
        }

        private void RequestChange(Item storage, Identifier tag, bool add)
        {
            if (GameMain.Client == null)
            {
                //single player: label it right away
                StorageLabels.Apply(storage, tag, add);
                return;
            }
            item.CreateClientEvent(this, new LabelEventData(storage.ID, tag, add));
            refreshMenuAt = Timing.TotalTime + 1.5;
        }

        public override void Unequip(Character character)
        {
            base.Unequip(character);
            if (character == Character.Controlled)
            {
                SetHovered(null);
                CloseMenu();
            }
        }
#endif
    }
}
