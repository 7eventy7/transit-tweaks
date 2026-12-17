using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;
using TransitTweaks.Framework;

namespace TransitTweaks.Menu;

/// <summary>
/// The vanilla destination box: one parchment dialogue, a "Choose destination:" title,
/// then one line per stop and Cancel. Vanilla pins it to the bottom. Centered puts it mid-screen.
/// </summary>
internal sealed class TransitMenu : IClickableMenu
{
    private const int PadX = 52;
    private const int PadTop = 44;
    private const int PadBottom = 36;
    private const int RowGap = 14;
    private const int IconSize = 28;
    private const int MarkerGap = 3;
    private const int StopIconSize = IconSize * 2;
    private const int IconGap = 18;
    private const int BannerHeight = 64;
    private const int BannerDrop = 58;
    private const int PriceRightPad = 20;
    private const float AreaScale = 0.58f;
    private const int TagPadX = 14;
    private const int TagPadY = 5;
    private const int ChipGap = 22;
    private static readonly Color ChipFill = new(196, 122, 72);
    private static readonly Color ChipText = new(255, 201, 121);
    private static readonly Color ChipTextDim = new(224, 154, 94);
    private static readonly Color ChipTextHover = new(255, 219, 160);
    private static readonly Color ChipShadow = new(92, 44, 22);
    private const int CloseSize = 48;
    private static readonly Rectangle CloseIcon = new(337, 494, 12, 12);
    private static readonly Rectangle Coin = new(193, 373, 9, 10);
    private static readonly Color HoverFill = new(255, 236, 196);
    private static readonly Color HoverEdge = new(186, 122, 62);

    private readonly string title;
    private readonly string cancelText;
    private readonly List<Line> lines = new();

    private Rectangle box;
    private Rectangle bannerBounds;
    private int bannerX;
    private int bannerY;
    private int textX;
    private int contentRight;
    private int lineHeight;
    private int areaColumn;
    private static Texture2D? roundTex;
    private Rectangle cancelRect;
    private Texture2D? hereIcon;
    private Texture2D? unavailableIcon;
    private int selection = -1;
    private int hover = -1;
    private bool keyNav;
    private bool armed;
    private bool traveling;
    private int scroll;
    private int listedStops;
    private int visibleStops;
    private bool scrolling;
    private int scrollGutter;
    private Rectangle listView;
    private Rectangle scrollTrack;
    private bool draggingScroll;
    private int dragGrab;
    private int laidCap = -1;
    private int laidHeight = -1;
    private bool laidCentered;

    public TransitMenu(string title, List<TransitRow> rows)
        : base(0, 0, 0, 0, showUpperRightCloseButton: false)
    {
        this.title = string.IsNullOrWhiteSpace(title)
            ? Game1.content.LoadString("Strings\\Locations:MineCart_ChooseDestination")
            : title;
        cancelText = SafeString("Strings\\Locations:MineCart_Destination_Cancel", "Cancel");

        bool headed = rows.Count(row => row.Stops.Count > 0 && !string.IsNullOrEmpty(row.Heading)) > 1;
        foreach (TransitRow row in rows)
        {
            if (row.Stops.Count == 0)
                continue;
            if (headed && !string.IsNullOrEmpty(row.Heading))
                lines.Add(Line.AsHeading(row.Heading));
            foreach (TransitStop stop in row.Stops)
                lines.Add(Line.AsStop(stop));
        }

        lines.Add(Line.AsCancel(cancelText));
        Layout();
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        base.gameWindowSizeChanged(oldBounds, newBounds);
        Layout();
    }

    public override void update(GameTime time)
    {
        base.update(time);
        if (Game1.activeClickableMenu != this || traveling)
            return;

        if (laidCap != ModEntry.Config.MaxVisibleStops || laidHeight != Game1.uiViewport.Height || laidCentered != ModEntry.Config.IsCentered)
            Layout();

        if (!armed)
        {
            bool mouseUp = Mouse.GetState().LeftButton == ButtonState.Released;
            bool buttonUp = GamePad.GetState(PlayerIndex.One).Buttons.A != ButtonState.Pressed;
            if (mouseUp && buttonUp)
                armed = true;
        }

        HandleHotkeys();
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (!armed || traveling)
            return;

        if (scrolling && scrollTrack.Contains(x, y))
        {
            draggingScroll = true;
            Rectangle thumb = Thumb();
            dragGrab = thumb.Contains(x, y) ? y - thumb.Y : thumb.Height / 2;
            MoveScrollFromPointer(y);
            return;
        }

        int index = Hit(x, y);
        if (index >= 0)
        {
            Activate(index);
            return;
        }

        if (!box.Contains(x, y) && !bannerBounds.Contains(x, y) && !cancelRect.Contains(x, y))
            exitThisMenu();
    }

    public override void receiveRightClick(int x, int y, bool playSound = true)
    {
    }

    public override void receiveScrollWheelAction(int direction)
    {
        if (!scrolling || direction == 0)
            return;
        int max = Math.Max(0, listedStops - visibleStops);
        scroll = Math.Clamp(scroll + (direction > 0 ? -1 : 1), 0, max);
    }

    public override void leftClickHeld(int x, int y)
    {
        if (draggingScroll)
            MoveScrollFromPointer(y);
    }

    public override void releaseLeftClick(int x, int y)
    {
        draggingScroll = false;
    }

    public override void receiveKeyPress(Keys key)
    {
        if (IsMenuBind(key.ToSButton()))
            return;
        base.receiveKeyPress(key);
    }

    public override void receiveGamePadButton(Buttons button)
    {
        if (button == Buttons.A && !(keyNav && selection >= 0))
        {
            base.receiveGamePadButton(button);
            return;
        }

        if (IsMenuBind(button.ToSButton()))
            return;
        base.receiveGamePadButton(button);
    }

    public override void performHoverAction(int x, int y)
    {
        base.performHoverAction(x, y);
        int found = Hit(x, y);
        if (found >= 0 && found != selection)
            keyNav = false;
        hover = found;
    }

    public override void draw(SpriteBatch b)
    {
        if (!Game1.options.showClearBackgrounds)
            b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.4f);

        SpriteText.drawStringWithScrollCenteredAt(b, title, bannerX, bannerY);
        DrawParchment(b, box);

        int shown = ShownIndex();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind == LineKind.Cancel)
                continue;
            Rectangle row = LineBounds(i);
            if (!listView.Intersects(row))
                continue;
            DrawLine(b, lines[i], row, i == shown);
        }

        if (ModEntry.Config.ShowSeparators)
            DrawSeparators(b);
        DrawScrollbar(b);

        int cancelIndex = CancelIndex();
        if (cancelIndex >= 0)
            DrawCancel(b, cancelRect, shown == cancelIndex);

        drawMouse(b);
    }

    private void HandleHotkeys()
    {
        ModConfig config = ModEntry.Config;
        if (Pressed(config.CloseKeys))
        {
            exitThisMenu();
            return;
        }

        if (Pressed(config.NextStopKeys))
        {
            int next = selection < 0 ? LastSelectable() : Step(selection, 1);
            if (next >= 0)
                Select(next);
        }
        else if (Pressed(config.PreviousStopKeys))
        {
            int previous = selection < 0 ? FirstSelectable() : Step(selection, -1);
            if (previous >= 0)
                Select(previous);
        }

        if (!Pressed(config.ConfirmKeys))
            return;

        bool controllerClick = ModEntry.Instance.Helper.Input.GetState(SButton.ControllerA) == SButtonState.Pressed
            || ModEntry.Instance.Helper.Input.GetState(SButton.ControllerB) == SButtonState.Pressed;
        if (keyNav && selection >= 0)
            Activate(selection);
        else if (!controllerClick && hover >= 0)
            Activate(hover);
    }

    private void Select(int index)
    {
        selection = index;
        keyNav = true;
        EnsureVisible(index);
        Rectangle bounds = LineBounds(index);
        Game1.setMousePosition(bounds.Center.X, bounds.Center.Y);
    }

    private void Activate(int index)
    {
        if (traveling || index < 0 || index >= lines.Count)
            return;

        Line line = lines[index];
        if (line.Kind == LineKind.Heading)
            return;
        if (line.Kind == LineKind.Cancel)
        {
            exitThisMenu();
            return;
        }

        TransitStop? stop = line.Stop;
        if (stop == null || !stop.CanTravel || stop.Travel == null)
        {
            Game1.playSound("cancel");
            return;
        }

        traveling = true;
        Game1.playSound("smallSelect");
        Action travel = stop.Travel;
        exitThisMenu(playSound: false);
        try
        {
            travel();
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Travel to '{stop.Label}' failed.\n{ex}", LogLevel.Error);
        }
    }

    private int ShownIndex()
    {
        if (keyNav && selection >= 0)
            return selection;
        return hover;
    }

    private void Layout()
    {
        IconLoader.Refresh();
        hereIcon = IconLoader.HereMarker();
        unavailableIcon = IconLoader.UnavailableMarker();
        bool anyIcon = false;
        foreach (Line line in lines)
        {
            if (line.Stop == null)
                continue;
            line.Icon = IconLoader.ForLabel(line.Display);
            if (line.Icon != null)
                anyIcon = true;
        }

        int uiW = Game1.uiViewport.Width;
        int uiH = Game1.uiViewport.Height;
        lineHeight = Math.Max(48, (int)(Game1.dialogueFont.MeasureString("Ay").Y + RowGap));
        areaColumn = 0;
        int widestName = 0;
        int stopCount = 0;
        foreach (Line line in lines)
        {
            if (line.Kind == LineKind.Cancel)
                continue;
            stopCount++;
            if (line.Stop == null)
                continue;
            SplitName(line.Display, out string name, out string area);
            int block = (int)Game1.dialogueFont.MeasureString(name).X;
            if (ShowsPrice(line.Stop))
                block += 14 + PriceWidth(line.Stop);
            else if (line.Stop.IsHere)
                block += MarkerGap + MarkerSize(hereIcon).X;
            else if (!line.Stop.Available)
                block += MarkerGap + MarkerSize(unavailableIcon).X;
            widestName = Math.Max(widestName, block);
            if (area.Length > 0)
                areaColumn = Math.Max(areaColumn, TagWidth(area));
        }

        int tagReserve = areaColumn > 0 ? areaColumn + ChipGap : 0;
        int iconSlot = anyIcon ? StopIconSize + IconGap : 0;
        int rightEdge = areaColumn > 0 ? 66 : PadX + PriceRightPad;
        int nameWidth = PadX + iconSlot + widestName + tagReserve + rightEdge;
        int bannerWidth = SpriteText.getWidthOfString(title) + 112;
        int bannerFit = bannerWidth + CloseSize + 24;
        int boxWidth = Math.Clamp(Math.Max(nameWidth + 48, bannerFit), 200, uiW - 24);
        int innerWidth = Math.Max(40, boxWidth - PadX - iconSlot - tagReserve - rightEdge);

        foreach (Line line in lines)
        {
            SplitName(line.Display, out string name, out _);
            int tail = 0;
            if (line.Stop != null && ShowsPrice(line.Stop))
                tail = 14 + PriceWidth(line.Stop);
            else if (line.Stop is { IsHere: true })
                tail = MarkerGap + MarkerSize(hereIcon).X;
            else if (line.Stop is { Available: false })
                tail = MarkerGap + MarkerSize(unavailableIcon).X;
            float width = Game1.dialogueFont.MeasureString(name).X;
            float room = Math.Max(40, innerWidth - tail);
            line.Scale = width <= room || width <= 0 ? 1f : Math.Max(0.55f, room / width);
        }

        if (anyIcon)
            lineHeight = Math.Max(lineHeight, StopIconSize + 8);

        listedStops = stopCount;
        int maxStops = ModEntry.Config.MaxVisibleStops;
        int fit = Math.Max(1, ListRoom(uiH) / Math.Max(1, lineHeight));
        visibleStops = Math.Min(listedStops, Math.Min(maxStops, fit));
        scrolling = listedStops > visibleStops;
        scrollGutter = scrolling ? 16 : 0;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, listedStops - visibleStops));
        if (scrollGutter > 0)
        {
            innerWidth = Math.Max(40, innerWidth - scrollGutter);
            foreach (Line line in lines)
            {
                SplitName(line.Display, out string name, out _);
                int tail = 0;
                if (line.Stop != null && ShowsPrice(line.Stop))
                    tail = 14 + PriceWidth(line.Stop);
                else if (line.Stop is { IsHere: true })
                    tail = MarkerGap + MarkerSize(hereIcon).X;
                else if (line.Stop is { Available: false })
                    tail = MarkerGap + MarkerSize(unavailableIcon).X;
                float width = Game1.dialogueFont.MeasureString(name).X;
                float room = Math.Max(40, innerWidth - tail);
                line.Scale = width <= room || width <= 0 ? 1f : Math.Max(0.55f, room / width);
            }
        }

        int rowsInBox = scrolling ? visibleStops : listedStops;
        int boxHeight = PadTop + rowsInBox * lineHeight + PadBottom;
        int stack = BannerDrop + boxHeight;
        int x = Math.Max(8, (uiW - boxWidth) / 2);
        int y = ModEntry.Config.IsCentered
            ? Math.Max(8, (uiH - stack) / 2)
            : Math.Max(8, uiH - stack - 8);
        bannerX = x + boxWidth / 2;
        bannerY = y;
        bannerBounds = new Rectangle(bannerX - bannerWidth / 2, bannerY, bannerWidth, BannerHeight);
        box = new Rectangle(x, y + BannerDrop, boxWidth, boxHeight);
        textX = box.X + PadX + iconSlot;
        contentRight = box.Right - (areaColumn > 0 ? 66 : PadX + PriceRightPad) - scrollGutter;
        listView = new Rectangle(box.X, box.Y + PadTop, box.Width, Math.Max(0, rowsInBox * lineHeight));
        scrollTrack = scrolling
            ? new Rectangle(box.Right - 48, listView.Y + 6, 8, Math.Max(8, listView.Height - 12))
            : Rectangle.Empty;
        laidCap = maxStops;
        laidHeight = uiH;
        laidCentered = ModEntry.Config.IsCentered;
        int closeX = Math.Max(bannerBounds.Right + 8, box.Right - 28);
        if (closeX + CloseSize > uiW - 4)
            closeX = uiW - CloseSize - 4;
        int closeY = bannerY + (BannerHeight - CloseSize) / 2;
        cancelRect = new Rectangle(closeX, closeY, CloseSize, CloseSize);
        width = uiW;
        height = uiH;
        if (selection >= lines.Count)
            selection = -1;
    }

    private void DrawLine(SpriteBatch b, Line line, Rectangle bounds, bool highlighted)
    {
        if (line.Kind == LineKind.Heading)
        {
            SpriteText.drawString(b, line.Display, box.X + PadX, bounds.Y);
            return;
        }

        if (line.Kind == LineKind.Cancel)
        {
            DrawCancel(b, bounds, highlighted);
            return;
        }

        if (highlighted)
            DrawRowFill(b, bounds);

        TransitStop? stop = line.Stop;
        bool dim = stop is { IsHere: true } || stop is { Available: false };
        int textY = bounds.Y + Math.Max(0, (bounds.Height - (int)(Game1.dialogueFont.MeasureString("Ay").Y * line.Scale)) / 2);

        if (line.Icon != null)
        {
            int iconY = bounds.Y + Math.Max(0, (bounds.Height - StopIconSize) / 2);
            int iconX = textX - IconGap - StopIconSize;
            DrawStopIcon(b, line.Icon, iconX, iconY, dim);
        }

        SplitName(line.Display, out string name, out string area);
        Utility.drawTextWithShadow(b, name, Game1.dialogueFont, new Vector2(textX, textY), dim ? Game1.textColor * 0.45f : Game1.textColor, line.Scale);
        float nameWidth = Game1.dialogueFont.MeasureString(name).X * line.Scale;
        if (stop is { IsHere: true })
            DrawMarker(b, hereIcon, textY, nameWidth, line.Scale);
        else if (stop is { Available: false })
            DrawMarker(b, unavailableIcon, textY, nameWidth, line.Scale);
        else if (stop != null && ShowsPrice(stop))
            DrawPrice(b, stop, textY, nameWidth, line.Scale);
        if (area.Length > 0)
            DrawAreaChip(b, area, bounds, dim ? ChipTextDim : highlighted ? ChipTextHover : ChipText);
        if (highlighted)
            DrawRowOutline(b, bounds);
    }

    /// <summary>A small rounded tag pinned to the far right, after the price.</summary>
    private void DrawAreaChip(SpriteBatch b, string area, Rectangle row, Color ink)
    {
        Vector2 size = Game1.dialogueFont.MeasureString(area) * AreaScale;
        int w = (int)Math.Ceiling(size.X) + TagPadX * 2;
        int h = Math.Min(row.Height - 8, (int)Math.Ceiling(size.Y) + TagPadY * 2);
        var chip = new Rectangle(contentRight - w, row.Y + (row.Height - h) / 2, w, h);
        DrawRound(b, new Rectangle(chip.X, chip.Y + 2, chip.Width, chip.Height), ChipShadow * 0.28f);
        DrawRound(b, chip, ChipFill);
        var text = new Vector2(chip.X + (chip.Width - size.X) / 2f, chip.Y + (chip.Height - size.Y) / 2f - 1f);
        b.DrawString(Game1.dialogueFont, area, text, ink, 0f, Vector2.Zero, AreaScale, SpriteEffects.None, 1f);
    }

    private static void DrawRound(SpriteBatch b, Rectangle rect, Color color)
    {
        Texture2D tex = RoundTexture();
        int cap = Math.Min(rect.Height, rect.Width);
        if (rect.Width <= cap + 1)
        {
            b.Draw(tex, rect, color);
            return;
        }

        b.Draw(tex, new Rectangle(rect.X, rect.Y, cap, rect.Height), color);
        b.Draw(tex, new Rectangle(rect.X + cap / 2, rect.Y, rect.Width - cap, rect.Height), new Rectangle(tex.Width / 2 - 1, 0, 2, tex.Height), color);
        b.Draw(tex, new Rectangle(rect.Right - cap, rect.Y, cap, rect.Height), color);
    }

    private static Texture2D RoundTexture()
    {
        if (roundTex != null)
            return roundTex;

        const int size = 48;
        var texture = new Texture2D(Game1.graphics.GraphicsDevice, size, size);
        var pixels = new Color[size * size];
        float radius = size / 2f - 0.5f;
        var center = new Vector2(size / 2f, size / 2f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                float alpha = MathHelper.Clamp(radius - distance + 0.75f, 0f, 1f);
                pixels[y * size + x] = new Color(alpha, alpha, alpha, alpha);
            }
        }

        texture.SetData(pixels);
        roundTex = texture;
        return texture;
    }

    /// <summary>
    /// Same two-pass shadow as <see cref="Utility.drawTextWithShadow"/>: three pixels left and down,
    /// then three pixels down, in the dialogue shadow color. The mask is white so the tint stays flat.
    /// Markers in Extras are drawn without it.
    /// </summary>
    private static void DrawStopIcon(SpriteBatch b, Texture2D icon, int x, int y, bool dim)
    {
        Texture2D mask = IconLoader.WhiteMask(icon);
        var shadow = new Color(221, 148, 84);
        var box = new Rectangle(x, y, StopIconSize, StopIconSize);
        b.Draw(mask, new Rectangle(box.X - 3, box.Y + 3, box.Width, box.Height), shadow);
        b.Draw(mask, new Rectangle(box.X, box.Y + 3, box.Width, box.Height), shadow);
        b.Draw(icon, box, dim ? Color.White * 0.45f : Color.White);
    }

    /// <summary>Current and inactive markers sit just after the stop name, at their own shape.</summary>
    private void DrawMarker(SpriteBatch b, Texture2D? icon, int textY, float nameWidth, float nameScale)
    {
        if (icon == null)
            return;
        Point size = MarkerSize(icon);
        int x = textX + (int)Math.Ceiling(nameWidth) + MarkerGap;
        int nameHeight = (int)(Game1.dialogueFont.MeasureString("Ay").Y * nameScale);
        int y = textY + Math.Max(0, (nameHeight - size.Y) / 2);
        b.Draw(icon, new Rectangle(x, y, size.X, size.Y), Color.White);
    }

    /// <summary>Scale the strip evenly. A square box was squashing the wide sprites.</summary>
    private static Point MarkerSize(Texture2D? icon)
    {
        if (icon == null || icon.Width <= 0 || icon.Height <= 0)
            return new Point(IconSize, IconSize);
        const float scale = 2.4f;
        return new Point((int)Math.Round(icon.Width * scale), (int)Math.Round(icon.Height * scale));
    }

    /// <summary>The warm fill, drawn before the name and the area chip.</summary>
    private static void DrawRowFill(SpriteBatch b, Rectangle row)
    {
        b.Draw(Game1.staminaRect, row, HoverFill * 0.72f);
    }

    /// <summary>Only the top and bottom edges, so the row stays open on the sides.</summary>
    private static void DrawRowOutline(SpriteBatch b, Rectangle row)
    {
        b.Draw(Game1.staminaRect, new Rectangle(row.X, row.Y, row.Width, 2), HoverEdge);
        b.Draw(Game1.staminaRect, new Rectangle(row.X, row.Bottom - 2, row.Width, 2), HoverEdge);
    }

    /// <summary>A hairline in the gap that is already between stops.</summary>
    private void DrawSeparators(SpriteBatch b)
    {
        int left = box.X + 48;
        int right = box.Right - 48;
        for (int i = 0; i < lines.Count - 1; i++)
        {
            if (lines[i].Kind != LineKind.Stop || lines[i + 1].Kind != LineKind.Stop)
                continue;
            Rectangle row = LineBounds(i);
            Rectangle next = LineBounds(i + 1);
            if (!listView.Intersects(row) || !listView.Intersects(next))
                continue;
            int y = (row.Bottom + next.Y) / 2 - 1;
            b.Draw(Game1.staminaRect, new Rectangle(left, y, Math.Max(8, right - left), 2), HoverEdge * 0.35f);
        }
    }

    private void DrawPrice(SpriteBatch b, TransitStop stop, int textY, float nameWidth, float nameScale)
    {
        string text = Utility.getNumberWithCommas(stop.Price) + "g";
        const float scale = 0.7f;
        Vector2 textSize = Game1.dialogueFont.MeasureString(text) * scale;
        bool shortOnGold = Game1.player.Money < stop.Price;
        const int coin = 16;
        int nameHeight = (int)(Game1.dialogueFont.MeasureString("Ay").Y * nameScale);
        int chipX = textX + (int)Math.Ceiling(nameWidth) + 14;
        int y = textY + Math.Max(0, (nameHeight - coin) / 2);
        b.Draw(Game1.mouseCursors, new Rectangle(chipX, y, coin, coin), Coin, Color.White);
        Color ink = shortOnGold ? new Color(148, 42, 36) : new Color(122, 74, 18);
        int textOffset = textY + (int)((nameHeight - textSize.Y) / 2f);
        b.DrawString(Game1.dialogueFont, text, new Vector2(chipX + coin + 6, textOffset), ink, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    private static bool ShowsPrice(TransitStop stop) => stop.Price > 0 && stop.CanTravel && !stop.IsHere;

    private static void DrawCancel(SpriteBatch b, Rectangle bounds, bool highlighted)
    {
        float scale = highlighted ? 4.6f : 4f;
        int size = (int)(CloseIcon.Width * scale);
        int x = bounds.Center.X - size / 2;
        int y = bounds.Center.Y - size / 2;
        b.Draw(Game1.mouseCursors, new Rectangle(x, y, size, size), CloseIcon, Color.White);
    }

    /// <summary>
    /// The game's own dialogue-box helper shifts and shrinks the parchment based on whatever
    /// question list is currently open, which left stops sitting above the frame. These are
    /// the same tiles, drawn at the rectangle we measured.
    /// </summary>
    private static void DrawParchment(SpriteBatch b, Rectangle area)
    {
        Texture2D texture = Game1.menuTexture;
        int x = area.X;
        int y = area.Y;
        int width = Math.Max(160, area.Width);
        int height = Math.Max(140, area.Height);
        Color tint = Color.White;
        b.Draw(texture, new Rectangle(x + 28, y + 28, width - 64, height - 64), new Rectangle(64, 128, 64, 64), tint);
        b.Draw(texture, new Vector2(x, y), new Rectangle(0, 0, 64, 64), tint);
        b.Draw(texture, new Vector2(x + width - 64, y), new Rectangle(192, 0, 64, 64), tint);
        b.Draw(texture, new Vector2(x + width - 64, y + height - 64), new Rectangle(192, 192, 64, 64), tint);
        b.Draw(texture, new Vector2(x, y + height - 64), new Rectangle(0, 192, 64, 64), tint);
        b.Draw(texture, new Rectangle(x + 64, y, Math.Max(0, width - 128), 64), new Rectangle(128, 0, 64, 64), tint);
        b.Draw(texture, new Rectangle(x + 64, y + height - 64, Math.Max(0, width - 128), 64), new Rectangle(128, 192, 64, 64), tint);
        b.Draw(texture, new Rectangle(x, y + 64, 64, Math.Max(0, height - 128)), new Rectangle(0, 128, 64, 64), tint);
        b.Draw(texture, new Rectangle(x + width - 64, y + 64, 64, Math.Max(0, height - 128)), new Rectangle(192, 128, 64, 64), tint);
    }

    /// <summary>
    /// "Stardew Valley - Bus Stop" becomes the name Bus Stop and the area Stardew Valley.
    /// A name with no dash is tagged Stardew Valley. Icons still use the original text.
    /// </summary>
    private static void SplitName(string label, out string name, out string area)
    {
        if (!ModEntry.Config.EnableAreaTags)
        {
            name = label;
            area = "";
            return;
        }

        IconLoader.Parts(label, out name, out area);
    }

    private static int TagWidth(string area)
    {
        return (int)Math.Ceiling(Game1.dialogueFont.MeasureString(area).X * AreaScale) + TagPadX * 2;
    }

    private static int PriceWidth(TransitStop stop)
    {
        string text = Utility.getNumberWithCommas(stop.Price) + "g";
        return (int)Math.Ceiling(Game1.dialogueFont.MeasureString(text).X * 0.7f) + 22;
    }

    /// <summary>
    /// Pixels the stop list may use before the banner or the box leaves the screen.
    /// Centered splits the spare space above and below the stack. The bottom style
    /// keeps that same stack on the lower margin, with the banner still under the top margin.
    /// </summary>
    private static int ListRoom(int uiHeight)
    {
        const int margin = 8;
        int maxStack = Math.Max(BannerDrop + PadTop + PadBottom + 32, uiHeight - margin * 2);
        return Math.Max(1, maxStack - BannerDrop - PadTop - PadBottom);
    }

    private Rectangle LineBounds(int index)
    {
        if (lines[index].Kind == LineKind.Cancel)
            return cancelRect;
        int row = 0;
        for (int i = 0; i < index; i++)
        {
            if (lines[i].Kind != LineKind.Cancel)
                row++;
        }

        int y = box.Y + PadTop + (row - scroll) * lineHeight;
        int inset = 4;
        int left = box.X + 36;
        int right = box.Right - 40 - scrollGutter;
        return new Rectangle(left, y + inset, Math.Max(8, right - left), lineHeight - inset * 2);
    }

    private void EnsureVisible(int index)
    {
        if (!scrolling || index < 0 || index >= lines.Count || lines[index].Kind == LineKind.Cancel)
            return;

        int row = 0;
        for (int i = 0; i < index; i++)
        {
            if (lines[i].Kind != LineKind.Cancel)
                row++;
        }

        if (row < scroll)
            scroll = row;
        else if (row >= scroll + visibleStops)
            scroll = row - visibleStops + 1;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, listedStops - visibleStops));
    }

    private void MoveScrollFromPointer(int y)
    {
        int max = Math.Max(0, listedStops - visibleStops);
        Rectangle thumb = Thumb();
        int travel = Math.Max(1, scrollTrack.Height - thumb.Height);
        int rel = y - scrollTrack.Y - dragGrab;
        scroll = Math.Clamp((int)Math.Round(rel * max / (float)travel), 0, max);
    }

    private Rectangle Thumb()
    {
        if (!scrolling || scrollTrack.Height <= 0 || listedStops <= 0)
            return Rectangle.Empty;
        int thumbH = Math.Max(20, scrollTrack.Height * visibleStops / listedStops);
        thumbH = Math.Min(thumbH, scrollTrack.Height);
        int max = Math.Max(1, listedStops - visibleStops);
        int travel = Math.Max(1, scrollTrack.Height - thumbH);
        int y = scrollTrack.Y + (int)Math.Round(travel * (scroll / (float)max));
        return new Rectangle(scrollTrack.X, y, scrollTrack.Width, thumbH);
    }

    private void DrawScrollbar(SpriteBatch b)
    {
        if (!scrolling)
            return;
        b.Draw(Game1.staminaRect, scrollTrack, HoverEdge * 0.28f);
        Rectangle thumb = Thumb();
        if (thumb.Height > 0)
            b.Draw(Game1.staminaRect, thumb, HoverEdge);
    }

    private int CancelIndex()
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].Kind == LineKind.Cancel)
                return i;
        }

        return -1;
    }

    private int Hit(int x, int y)
    {
        int cancel = CancelIndex();
        if (cancel >= 0 && cancelRect.Contains(x, y))
            return cancel;

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind != LineKind.Stop)
                continue;
            Rectangle bounds = LineBounds(i);
            if (listView.Contains(x, y) && bounds.Contains(x, y))
                return i;
        }

        return -1;
    }

    private int FirstSelectable()
    {
        for (int i = 0; i < lines.Count; i++)
        {
            if (IsHotkeyStop(i))
                return i;
        }

        return -1;
    }

    private int LastSelectable()
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (IsHotkeyStop(i))
                return i;
        }

        return -1;
    }

    /// <summary>Stops the next and previous keys can land on. The current stop and locked stops stay hoverable.</summary>
    private bool IsHotkeyStop(int index)
    {
        if (index < 0 || index >= lines.Count)
            return false;
        Line line = lines[index];
        return line.Kind == LineKind.Stop && line.Stop is { CanTravel: true };
    }

    /// <summary>
    /// Move through the close button and the stops. The close button sits above the list,
    /// so it is the step before the first destination and the step after the last one.
    /// </summary>
    private int Step(int from, int step)
    {
        var order = new List<int>();
        int cancel = CancelIndex();
        if (cancel >= 0)
            order.Add(cancel);
        for (int i = 0; i < lines.Count; i++)
        {
            if (IsHotkeyStop(i))
                order.Add(i);
        }

        if (order.Count == 0)
            return -1;

        int at = order.IndexOf(from);
        if (at < 0)
            return step > 0 ? LastSelectable() : FirstSelectable();

        int next = at + (step > 0 ? 1 : -1);
        if (next < 0)
            next = order.Count - 1;
        else if (next >= order.Count)
            next = 0;
        return order[next];
    }

    private static string SafeString(string key, string fallback)
    {
        try
        {
            string value = Game1.content.LoadString(key);
            return string.IsNullOrWhiteSpace(value) || value == key ? fallback : value;
        }
        catch
        {
            return fallback;
        }
    }

    private static bool Pressed(KeybindList list) => list.IsBound && list.JustPressed();

    private static bool IsMenuBind(SButton button)
    {
        ModConfig config = ModEntry.Config;
        return Contains(config.NextStopKeys, button)
            || Contains(config.PreviousStopKeys, button)
            || Contains(config.ConfirmKeys, button)
            || Contains(config.CloseKeys, button);
    }

    private static bool Contains(KeybindList list, SButton button)
    {
        foreach (Keybind keybind in list.Keybinds)
        {
            if (keybind.Buttons.Length == 1 && keybind.Buttons[0] == button)
                return true;
        }

        return false;
    }

    private enum LineKind
    {
        Stop,
        Heading,
        Cancel
    }

    private sealed class Line
    {
        public LineKind Kind { get; private init; }
        public TransitStop? Stop { get; private init; }
        public string Display { get; private init; } = "";
        public Texture2D? Icon { get; set; }
        public float Scale { get; set; } = 1f;

        public static Line AsStop(TransitStop stop)
        {
            return new Line { Kind = LineKind.Stop, Stop = stop, Display = StopRenames.Apply(stop.Label) };
        }

        public static Line AsHeading(string heading) => new() { Kind = LineKind.Heading, Display = heading };

        public static Line AsCancel(string text) => new() { Kind = LineKind.Cancel, Display = text };
    }
}
