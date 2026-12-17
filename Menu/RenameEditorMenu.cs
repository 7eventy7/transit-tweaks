using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;
using TransitTweaks.Framework;

namespace TransitTweaks.Menu;

/// <summary>
/// Find/replace list opened from the config page. Mouse and keyboard only;
/// controller navigation is left to the config menu underneath.
/// </summary>
internal sealed class RenameEditorMenu : IClickableMenu
{
    private const int RowGap = 10;
    private const int RemoveScale = 3;
    private const float ButtonZoom = 2.5f;
    private const int ButtonBarOverlap = 28;
    private const int ButtonBarLift = 10;
    private const int ButtonSidePad = 72;
    private const int ButtonGap = 88;

    private static IClickableMenu? host;
    private static IClickableMenu.onExit? hostExit;
    private int hoveredButton = -1;

    private readonly List<Row> rows = new();
    private readonly Texture2D boxTexture;
    private TextBox? focused;
    private int scroll;
    private bool draggingBar;
    private bool writeOnClose;
    private Rectangle listView;
    private Rectangle addButton;
    private Rectangle buttonBar;
    private Rectangle cancelButton;
    private Rectangle saveButton;
    private Rectangle saveCloseButton;
    private Rectangle barTrack;
    private Rectangle barThumb;
    private int rowHeight;

    public static bool Pending { get; set; }

    private static bool open;

    /// <summary>The rename page is about to replace the config page. The page to return to was stored on the previous tick.</summary>
    public static void Remember()
    {
        if (!open)
            Pending = true;
    }

    public static void Tick()
    {
        if (!Pending)
            NoteHost();
        OpenPending();
    }

    private static void NoteHost()
    {
        if (open)
            return;
        IClickableMenu? menu = Game1.activeClickableMenu is TitleMenu
            ? TitleMenu.subMenu
            : Game1.activeClickableMenu;
        while (menu?.GetChildMenu() != null)
            menu = menu.GetChildMenu();
        if (menu == null || menu is RenameEditorMenu || menu.GetType().Name != "SpecificModConfigMenu")
            return;
        host = menu;
        hostExit = menu.exitFunction;
    }

    public RenameEditorMenu()
        : base(0, 0, 800, 600, showUpperRightCloseButton: false)
    {
        open = true;
        boxTexture = Game1.content.Load<Texture2D>("LooseSprites\\textBox");
        foreach (NameSwap swap in ModEntry.Config.Renames ?? new List<NameSwap>())
        {
            if (swap == null)
                continue;
            rows.Add(MakeRow(swap.Find, swap.Replace));
        }
        if (rows.Count == 0)
            rows.Add(MakeRow("", ""));
        Place();
    }

    public static void OpenPending()
    {
        if (!Pending || open)
        {
            Pending = false;
            return;
        }
        Pending = false;
        if (host == null || host is RenameEditorMenu)
            return;

        var editor = new RenameEditorMenu();
        IClickableMenu main = host;
        var exit = hostExit;

        // In a loaded save, GMCM drops the mod's page when a link is clicked.
        // Put that page back, then open this window on top of it.
        if (Game1.activeClickableMenu is TitleMenu)
        {
            TitleMenu.subMenu = editor;
            editor.exitFunction = () =>
            {
                TitleMenu.subMenu = main;
                main.exitFunction = exit;
            };
        }
        else
        {
            IClickableMenu? parent = main.GetParentMenu();
            if (parent != null)
                parent.SetChildMenu(main);
            main.exitFunction = exit;
            main.SetChildMenu(editor);
        }

        Game1.playSound("bigSelect");
    }

    public override bool readyToClose() => false;

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        Place();
    }

    protected override void cleanupBeforeExit()
    {
        open = false;
        if (writeOnClose)
            Commit();
        ClearFocus();
    }

    public override void performHoverAction(int x, int y)
    {
        int first = scroll;
        int last = Math.Min(rows.Count, first + VisibleCount());
        for (int i = 0; i < rows.Count; i++)
        {
            if (i >= first && i < last)
                rows[i].Remove.tryHover(x, y, 0.5f);
            else
                rows[i].Remove.scale = rows[i].Remove.baseScale;
        }
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        Layout();
        if (cancelButton.Contains(x, y))
        {
            writeOnClose = false;
            exitThisMenu();
            return;
        }
        if (saveCloseButton.Contains(x, y))
        {
            writeOnClose = true;
            Game1.playSound("money");
            exitThisMenuNoSound();
            return;
        }
        if (saveButton.Contains(x, y))
        {
            Commit();
            Game1.playSound("money");
            return;
        }

        if (addButton.Contains(x, y))
        {
            rows.Add(MakeRow("", ""));
            ClampScroll();
            scroll = Math.Max(0, rows.Count - VisibleCount());
            Focus(rows[^1].Find);
            Game1.playSound("shwip");
            return;
        }

        if (barThumb.Width > 0 && barTrack.Contains(x, y))
        {
            draggingBar = true;
            MoveThumb(y);
            return;
        }

        int first = scroll;
        int last = Math.Min(rows.Count, first + VisibleCount());
        for (int i = first; i < last; i++)
        {
            Row row = rows[i];
            if (row.Remove.containsPoint(x, y))
            {
                if (row.Find.Selected || row.Replace.Selected)
                    ClearFocus();
                rows.RemoveAt(i);
                if (rows.Count == 0)
                    rows.Add(MakeRow("", ""));
                ClampScroll();
                Game1.playSound("shwip");
                return;
            }
            if (Bounds(row.Find).Contains(x, y))
            {
                Focus(row.Find);
                return;
            }
            if (Bounds(row.Replace).Contains(x, y))
            {
                Focus(row.Replace);
                return;
            }
        }

        ClearFocus();
    }

    public override void leftClickHeld(int x, int y)
    {
        if (draggingBar)
            MoveThumb(y);
    }

    public override void releaseLeftClick(int x, int y)
    {
        draggingBar = false;
    }

    public override void receiveScrollWheelAction(int direction)
    {
        if (direction > 0)
            scroll--;
        else if (direction < 0)
            scroll++;
        ClampScroll();
    }

    public override void receiveKeyPress(Keys key)
    {
        // E is the menu key in a loaded save. While a field is focused it has to type.
        bool menuKey = Game1.options.doesInputListContain(Game1.options.menuButton, key);
        if (key == Keys.Escape || (menuKey && focused == null))
        {
            writeOnClose = false;
            exitThisMenu();
            return;
        }
        if (menuKey)
            return;
        if (key == Keys.Tab)
        {
            KeyboardState keys = Game1.GetKeyboardState();
            MoveFocus(keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift));
        }
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.45f);
        // Drawn first so the dialogue box covers the top edge and the bar reads as attached.
        IClickableMenu.drawTextureBox(b, buttonBar.X, buttonBar.Y, buttonBar.Width, buttonBar.Height, Color.White);
        Game1.drawDialogueBox(xPositionOnScreen, yPositionOnScreen, width, height, speaker: false, drawOnlyBox: true);
        Layout();

        string title = ModEntry.T("config.section.renames");
        Vector2 titleSize = Game1.dialogueFont.MeasureString(title);
        float titleY = yPositionOnScreen + 112;
        Utility.drawTextWithShadow(
            b,
            title,
            Game1.dialogueFont,
            new Vector2(xPositionOnScreen + (width - titleSize.X) / 2f, titleY),
            Game1.textColor);

        string note = ModEntry.T("config.renames.note");
        Vector2 noteSize = Game1.smallFont.MeasureString(note);
        Utility.drawTextWithShadow(
            b,
            note,
            Game1.smallFont,
            new Vector2(xPositionOnScreen + (width - noteSize.X) / 2f, titleY + titleSize.Y + 4),
            Game1.textColor);

        DrawButton(b, addButton, ModEntry.T("config.rename.add"), addButton.Contains(Game1.getOldMouseX(), Game1.getOldMouseY()));

        int textY = listView.Y - 28;
        Utility.drawTextWithShadow(b, ModEntry.T("config.rename.find"), Game1.smallFont, new Vector2(rows[0].Find.X, textY), Game1.textColor);
        Utility.drawTextWithShadow(b, ModEntry.T("config.rename.replace"), Game1.smallFont, new Vector2(rows[0].Replace.X, textY), Game1.textColor);

        int first = scroll;
        int last = Math.Min(rows.Count, first + VisibleCount());
        for (int i = first; i < last; i++)
        {
            Row row = rows[i];
            DrawRowNumber(b, i + 1, row.Find.Y);
            row.Find.Draw(b);
            row.Replace.Draw(b);
            row.Remove.draw(b);
        }

        if (rows.Count > VisibleCount())
        {
            b.Draw(Game1.staminaRect, barTrack, Color.Black * 0.25f);
            b.Draw(Game1.staminaRect, barThumb, Color.White * 0.85f);
        }

        DrawGmcmButton(b, cancelButton, ModEntry.T("config.rename.cancel"), 0);
        DrawGmcmButton(b, saveButton, ModEntry.T("config.rename.save"), 1);
        DrawGmcmButton(b, saveCloseButton, ModEntry.T("config.rename.saveClose"), 2);
        drawMouse(b);
    }

    private void Place()
    {
        string cancel = ModEntry.T("config.rename.cancel");
        string save = ModEntry.T("config.rename.save");
        string saveClose = ModEntry.T("config.rename.saveClose");
        float previousZoom = SpriteText.fontPixelZoom;
        SpriteText.fontPixelZoom = ButtonZoom;
        int barWidth = SpriteText.getWidthOfString(cancel)
            + SpriteText.getWidthOfString(save)
            + SpriteText.getWidthOfString(saveClose)
            + ButtonSidePad * 2
            + ButtonGap * 2;
        SpriteText.fontPixelZoom = previousZoom;
        int barHeight = 76;
        int hang = barHeight - ButtonBarOverlap;
        width = Math.Clamp(Game1.uiViewport.Width - 80, 720, 1080);
        barWidth = Math.Min(barWidth, width - 80);
        height = Math.Clamp(Game1.uiViewport.Height - 96 - hang, 380, 640);
        int stack = height + hang;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - stack) / 2;
        buttonBar = new Rectangle(xPositionOnScreen + (width - barWidth) / 2, yPositionOnScreen + height - ButtonBarOverlap - ButtonBarLift, barWidth, barHeight);
        Layout();
    }

    private void Layout()
    {
        int innerLeft = xPositionOnScreen + 72;
        int innerRight = xPositionOnScreen + width - 72;
        int innerWidth = innerRight - innerLeft;
        int removeSize = 12 * RemoveScale;
        rowHeight = boxTexture.Height + RowGap;

        float titleY = yPositionOnScreen + 112;
        float titleH = Game1.dialogueFont.MeasureString(ModEntry.T("config.section.renames")).Y;
        float noteH = Game1.smallFont.MeasureString(ModEntry.T("config.renames.note")).Y;
        Vector2 addSize = Game1.smallFont.MeasureString(ModEntry.T("config.rename.add"));
        int addWidth = (int)Math.Ceiling(addSize.X) + 62;
        int addHeight = (int)Math.Ceiling(addSize.Y) + 28;
        int addY = (int)(titleY + titleH + 8 + noteH + 16);
        addButton = new Rectangle(innerRight - addWidth, addY, addWidth, addHeight);

        float previousZoom = SpriteText.fontPixelZoom;
        SpriteText.fontPixelZoom = ButtonZoom;
        int textHeight = SpriteText.getHeightOfString(ModEntry.T("config.rename.saveClose"));
        int nudge = (int)((4f - ButtonZoom) * 4f);
        int visibleTop = buttonBar.Y + ButtonBarOverlap;
        int visibleHeight = buttonBar.Height - ButtonBarOverlap;
        PlaceBottomButtons(buttonBar.X + ButtonSidePad, buttonBar.Right - ButtonSidePad, visibleTop + (visibleHeight - textHeight) / 2 - nudge - 5);
        SpriteText.fontPixelZoom = previousZoom;

        int listTop = addButton.Bottom + 36;
        int listBottom = yPositionOnScreen + height - 72;
        int visible = Math.Max(1, (listBottom - listTop) / rowHeight);
        listView = new Rectangle(innerLeft, listTop, innerWidth, visible * rowHeight);

        bool scrolling = rows.Count > visible;
        int contentRight = scrolling ? innerRight - 20 : innerRight;
        int numberGutter = (int)Math.Ceiling(Game1.smallFont.MeasureString(Math.Max(1, rows.Count).ToString()).X) + 14;
        int fieldsLeft = innerLeft + numberGutter;
        int boxWidth = Math.Max(160, (contentRight - fieldsLeft - 16 - removeSize - 16) / 2);

        for (int i = 0; i < rows.Count; i++)
        {
            int y = listTop + (i - scroll) * rowHeight;
            Row row = rows[i];
            PlaceBox(row.Find, fieldsLeft, y, boxWidth);
            PlaceBox(row.Replace, fieldsLeft + boxWidth + 16, y, boxWidth);
            int removeX = fieldsLeft + boxWidth + 16 + boxWidth + 16;
            int removeY = y + (boxTexture.Height - removeSize) / 2;
            row.Remove.bounds = new Rectangle(removeX, removeY, removeSize, removeSize);
        }

        if (scrolling)
        {
            barTrack = new Rectangle(innerRight - 10, listTop, 8, listView.Height);
            int thumbH = Math.Max(24, barTrack.Height * visible / rows.Count);
            int travel = barTrack.Height - thumbH;
            int maxScroll = Math.Max(1, rows.Count - visible);
            int thumbY = barTrack.Y + travel * scroll / maxScroll;
            barThumb = new Rectangle(barTrack.X, thumbY, barTrack.Width, thumbH);
        }
        else
        {
            barTrack = Rectangle.Empty;
            barThumb = Rectangle.Empty;
        }
    }

    /// <summary>One number for the find and replace boxes on this row, right-aligned in the gutter.</summary>
    private void DrawRowNumber(SpriteBatch b, int number, int boxY)
    {
        string label = number.ToString();
        Vector2 size = Game1.smallFont.MeasureString(label);
        float x = rows[0].Find.X - 14 - size.X;
        float y = boxY + (boxTexture.Height - size.Y) / 2f;
        Utility.drawTextWithShadow(b, label, Game1.smallFont, new Vector2(x, y), Game1.textColor * 0.55f, 1f, -1f, -1, -1, 0.45f);
    }

    private int VisibleCount() => Math.Max(1, listView.Height / Math.Max(1, rowHeight));

    private void ClampScroll()
    {
        int max = Math.Max(0, rows.Count - VisibleCount());
        if (scroll < 0)
            scroll = 0;
        if (scroll > max)
            scroll = max;
    }

    private void MoveThumb(int mouseY)
    {
        int visible = VisibleCount();
        int maxScroll = Math.Max(1, rows.Count - visible);
        int travel = Math.Max(1, barTrack.Height - barThumb.Height);
        float t = (mouseY - barTrack.Y - barThumb.Height / 2f) / travel;
        scroll = (int)Math.Round(Math.Clamp(t, 0f, 1f) * maxScroll);
        ClampScroll();
    }

    private void Focus(TextBox box)
    {
        foreach (Row row in rows)
        {
            if (row.Find != box)
                row.Find.Selected = false;
            if (row.Replace != box)
                row.Replace.Selected = false;
        }
        box.Selected = true;
        focused = box;
        int index = rows.FindIndex(row => row.Find == box || row.Replace == box);
        if (index < 0)
            return;
        if (index < scroll)
            scroll = index;
        int visible = VisibleCount();
        if (index >= scroll + visible)
            scroll = index - visible + 1;
        ClampScroll();
    }

    private void ClearFocus()
    {
        foreach (Row row in rows)
        {
            row.Find.Selected = false;
            row.Replace.Selected = false;
        }
        focused = null;
        if (Game1.keyboardDispatcher?.Subscriber != null)
            Game1.keyboardDispatcher.Subscriber = null;
    }

    private void MoveFocus(bool backward)
    {
        var boxes = new List<TextBox>(rows.Count * 2);
        foreach (Row row in rows)
        {
            boxes.Add(row.Find);
            boxes.Add(row.Replace);
        }
        if (boxes.Count == 0)
            return;
        int index = focused == null ? -1 : boxes.IndexOf(focused);
        if (index < 0)
            index = backward ? 0 : -1;
        index = backward ? index - 1 : index + 1;
        if (index < 0)
            index = boxes.Count - 1;
        if (index >= boxes.Count)
            index = 0;
        Focus(boxes[index]);
    }

    private void Commit()
    {
        var saved = new List<NameSwap>();
        foreach (Row row in rows)
        {
            string find = row.Find.Text?.Trim() ?? "";
            string replace = row.Replace.Text?.Trim() ?? "";
            if (find.Length == 0 && replace.Length == 0)
                continue;
            saved.Add(new NameSwap { Find = find, Replace = replace });
        }
        ModEntry.Config.Renames = saved;
        ModEntry.Instance.Helper.WriteConfig(ModEntry.Config);
    }

    private Row MakeRow(string find, string replace)
    {
        return new Row(MakeBox(find), MakeBox(replace));
    }

    private void PlaceBottomButtons(int left, int right, int y)
    {
        string cancel = ModEntry.T("config.rename.cancel");
        string save = ModEntry.T("config.rename.save");
        string saveClose = ModEntry.T("config.rename.saveClose");
        int cancelW = SpriteText.getWidthOfString(cancel);
        int saveW = SpriteText.getWidthOfString(save);
        int saveCloseW = SpriteText.getWidthOfString(saveClose);
        int height = SpriteText.getHeightOfString(cancel);
        int span = right - left;
        int total = cancelW + saveW + saveCloseW;
        int gap = (span - total) / 2;
        int leftOffset = 0;
        if (gap < 32)
        {
            leftOffset = -((32 - gap) / 2) * 2;
            gap = 32;
        }
        int x = left + leftOffset;
        cancelButton = new Rectangle(x, y, cancelW, height);
        saveButton = new Rectangle(x + cancelW + gap, y, saveW, height);
        saveCloseButton = new Rectangle(saveButton.Right + gap, y, saveCloseW, height);
    }

    private TextBox MakeBox(string text)
    {
        var box = new TextBox(boxTexture, null, Game1.smallFont, Game1.textColor)
        {
            limitWidth = false,
            textLimit = 200
        };
        box.Text = text ?? "";
        return box;
    }

    private static void PlaceBox(TextBox box, int x, int y, int width)
    {
        box.X = x;
        box.Y = y;
        box.Width = width;
    }

    private static Rectangle Bounds(TextBox box) => new(box.X, box.Y, box.Width, box.Height);

    private void DrawGmcmButton(SpriteBatch b, Rectangle rect, string label, int index)
    {
        bool hover = rect.Contains(Game1.getOldMouseX(), Game1.getOldMouseY());
        if (hover && hoveredButton != index)
            Game1.playSound("shiny4");
        if (hover)
            hoveredButton = index;
        else if (hoveredButton == index)
            hoveredButton = -1;
        float previousZoom = SpriteText.fontPixelZoom;
        SpriteText.fontPixelZoom = ButtonZoom;
        SpriteText.drawString(
            b,
            label,
            rect.X,
            rect.Y,
            layerDepth: 1f,
            color: hover ? SpriteText.color_Gray : null);
        SpriteText.fontPixelZoom = previousZoom;
    }

    private static void DrawButton(SpriteBatch b, Rectangle rect, string label, bool hover)
    {
        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            rect.X,
            rect.Y,
            rect.Width,
            rect.Height,
            hover ? Color.Wheat : Color.White,
            1f,
            drawShadow: false);
        Vector2 size = Game1.smallFont.MeasureString(label);
        Utility.drawTextWithShadow(
            b,
            label,
            Game1.smallFont,
            new Vector2(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f + 2),
            Game1.textColor);
    }

    private sealed class Row
    {
        public readonly TextBox Find;
        public readonly TextBox Replace;
        public readonly ClickableTextureComponent Remove;

        public Row(TextBox find, TextBox replace)
        {
            Find = find;
            Replace = replace;
            Remove = new ClickableTextureComponent(
                new Rectangle(0, 0, 12 * RemoveScale, 12 * RemoveScale),
                Game1.mouseCursors,
                new Rectangle(337, 494, 12, 12),
                RemoveScale);
        }
    }
}
