using System.Globalization;
using System.Text;
using LUMOS.UI;
using LUMOS.Core;

using LUMOS.Sdk;
namespace LUMOS.App.People;

public sealed record LumosContactRecord(
    String Id,
    String Name,
    String Phone,
    String Email,
    String Company,
    String Notes,
    Boolean IsFavorite);

/// <summary>
/// 100% Pure .NET 11 NativeAOT People (Contacts) application for LUMOS OS.
/// Persists contacts in /data/lumos/contacts.cfg, provides All &amp; Favorites pivots,
/// live search, monogram avatars, full contact detail cards, add/edit forms wired directly
/// to the LUMOS keyboard (tap field to type, Back to hide), and LUMUI monochrome bottom AppBar.
/// </summary>
public sealed class LumosPeopleApp
{
    private const String StorePath = "/data/lumos/contacts.cfg";

    private readonly ILumosAppContext _rt;
    private readonly List<LumosContactRecord> _contacts = [];
    private Int32 _tab; // 0=All, 1=Favorites
    private String _searchQuery = String.Empty;
    private Boolean _searchKeyboardOpen;
    private Int32 _scrollPx;
    private Int32 _contentH;
    private Int32 _viewH;

    private String? _selectedId;
    private Boolean _editorOpen;
    private String? _editingId;
    private String _draftName = String.Empty;
    private String _draftPhone = String.Empty;
    private String _draftEmail = String.Empty;
    private String _draftCompany = String.Empty;
    private String _draftNotes = String.Empty;
    private Boolean _draftFavorite;
    private Int32 _editorFocusField; // 0=Name, 1=Phone, 2=Email, 3=Company, 4=Notes
    private Boolean _editorKeyboardOpen;

    private Boolean _overflowOpen;
    private LumuiConfirmDialog? _confirm;

    public LumosPeopleApp(ILumosAppContext rt)
    {
        _rt = rt;
        LoadContacts();
    }

    public Boolean OnHardwareBack()
    {
        if (_confirm is not null)
        {
            _confirm = null;
            return true;
        }

        if (_overflowOpen)
        {
            _overflowOpen = false;
            return true;
        }

        if (_editorOpen)
        {
            if (_editorKeyboardOpen)
            {
                _editorKeyboardOpen = false;
                return true;
            }

            _editorOpen = false;
            return true;
        }

        if (!String.IsNullOrEmpty(_selectedId))
        {
            _selectedId = null;
            return true;
        }

        if (_searchKeyboardOpen)
        {
            _searchKeyboardOpen = false;
            return true;
        }

        if (!String.IsNullOrEmpty(_searchQuery))
        {
            _searchQuery = String.Empty;
            _scrollPx = 0;
            return true;
        }

        if (_tab != 0)
        {
            _tab = 0;
            _scrollPx = 0;
            return true;
        }

        return false;
    }

    public void Scroll(Int32 deltaY)
    {
        if (!_editorOpen && String.IsNullOrEmpty(_selectedId))
        {
            Int32 viewH = _viewH > 0 ? _viewH : Math.Max(_rt.Display.Canvas.Sc(140), _rt.Display.Canvas.Height - _rt.Display.NavBarHeight - LumuiChrome.AppBarHeight(_rt.Display.Canvas) - LumuiChrome.StatusBarHeight(_rt.Display.Canvas));
            Int32 maxScroll = Math.Max(0, _contentH - viewH);
            _scrollPx = Math.Clamp(_scrollPx + deltaY, 0, maxScroll);
        }
    }

    public Boolean HandleAction(LiteAction action, Int32 param, String? strParam)
    {
        if (_confirm is not null)
        {
            if (action == LiteAction.ConfirmCancel)
            {
                _confirm = null;
                return true;
            }

            if (action == LiteAction.ConfirmAccept)
            {
                String? deleteId = _selectedId;
                _confirm = null;
                if (!String.IsNullOrEmpty(deleteId))
                {
                    _contacts.RemoveAll(c => c.Id.Equals(deleteId, StringComparison.Ordinal));
                    SaveContacts();
                    _selectedId = null;
                }

                return true;
            }

            return true;
        }

        switch (action)
        {
            case LiteAction.AppBarToggleOverflow:
                _overflowOpen = !_overflowOpen;
                return true;

            case LiteAction.PeopleTab:
                _overflowOpen = false;
                _searchKeyboardOpen = false;
                _tab = Math.Clamp(param, 0, 1);
                _scrollPx = 0;
                return true;

            case LiteAction.PeopleFocusSearch:
                _overflowOpen = false;
                _searchKeyboardOpen = true;
                return true;

            case LiteAction.PeopleClearSearch:
                _searchQuery = String.Empty;
                _searchKeyboardOpen = false;
                _scrollPx = 0;
                return true;

            case LiteAction.PeopleSelect:
                _overflowOpen = false;
                _searchKeyboardOpen = false;
                if (!String.IsNullOrEmpty(strParam))
                {
                    _selectedId = strParam;
                }

                return true;

            case LiteAction.PeopleBack:
                _overflowOpen = false;
                if (_editorOpen)
                {
                    _editorKeyboardOpen = false;
                    _editorOpen = false;
                }
                else
                {
                    _selectedId = null;
                }

                return true;

            case LiteAction.PeopleNew:
                _overflowOpen = false;
                _searchKeyboardOpen = false;
                _editingId = null;
                _draftName = String.Empty;
                _draftPhone = String.Empty;
                _draftEmail = String.Empty;
                _draftCompany = String.Empty;
                _draftNotes = String.Empty;
                _draftFavorite = _tab == 1;
                _editorFocusField = 0;
                _editorKeyboardOpen = false;
                _editorOpen = true;
                return true;

            case LiteAction.PeopleEdit:
            {
                _overflowOpen = false;
                LumosContactRecord? cur = FindSelected();
                if (cur is not null)
                {
                    _editingId = cur.Id;
                    _draftName = cur.Name;
                    _draftPhone = cur.Phone;
                    _draftEmail = cur.Email;
                    _draftCompany = cur.Company;
                    _draftNotes = cur.Notes;
                    _draftFavorite = cur.IsFavorite;
                    _editorFocusField = 0;
                    _editorKeyboardOpen = false;
                    _editorOpen = true;
                }

                return true;
            }

            case LiteAction.PeopleFocusField:
                _editorFocusField = Math.Clamp(param, 0, 4);
                _editorKeyboardOpen = true;
                return true;

            case LiteAction.PeopleSave:
                _overflowOpen = false;
                _editorKeyboardOpen = false;
                SaveEditorDraft();
                return true;

            case LiteAction.PeopleToggleFavorite:
            {
                _overflowOpen = false;
                LumosContactRecord? cur = FindSelected();
                if (cur is not null)
                {
                    Int32 idx = _contacts.FindIndex(c => c.Id.Equals(cur.Id, StringComparison.Ordinal));
                    if (idx >= 0)
                    {
                        _contacts[idx] = cur with { IsFavorite = !cur.IsFavorite };
                        SaveContacts();
                    }
                }

                return true;
            }

            case LiteAction.PeopleDeleteRequest:
            {
                _overflowOpen = false;
                LumosContactRecord? cur = FindSelected();
                if (cur is not null)
                {
                    _confirm = new LumuiConfirmDialog(
                        Title: $"Delete {cur.Name}?",
                        Message: "This contact will be permanently removed from your device.",
                        ConfirmLabel: "Delete",
                        ConfirmGlyph: LumuiDesignTokens.Glyphs.Trash,
                        IsDanger: true,
                        ConfirmAction: LiteAction.ConfirmAccept);
                }

                return true;
            }

            case LiteAction.KeyChar:
                if (!String.IsNullOrEmpty(strParam))
                {
                    AppendTypedText(strParam);
                }

                return true;

            case LiteAction.KeyBackspace:
                BackspaceTypedText();
                return true;

            case LiteAction.KeyEnter:
                if (_editorOpen)
                {
                    if (_editorFocusField < 4)
                    {
                        _editorFocusField++;
                    }
                    else
                    {
                        _editorKeyboardOpen = false;
                    }
                }
                else
                {
                    _searchKeyboardOpen = false;
                }

                return true;

            default:
                return false;
        }
    }

    public void Render(FramebufferCanvas fb, List<HitBox> hits, LiteTheme th, Int32 barH, Int32 navH)
    {
        fb.FillRect(0, 0, fb.Width, fb.Height, th.Bg);
        Int32 pad = LumuiChrome.PagePad(fb);
        Int32 fw = fb.Width - (pad * 2);

        if (_editorOpen)
        {
            RenderEditor(fb, hits, th, barH, navH, pad, fw);
        }
        else if (!String.IsNullOrEmpty(_selectedId))
        {
            RenderDetail(fb, hits, th, barH, navH, pad, fw);
        }
        else
        {
            RenderList(fb, hits, th, barH, navH, pad, fw);
        }

        if (_confirm is not null)
        {
            LumuiChrome.DrawConfirmSheet(fb, hits, th, navH, _confirm);
        }
    }

    private void RenderList(FramebufferCanvas fb, List<HitBox> hits, LiteTheme th, Int32 barH, Int32 navH, Int32 pad, Int32 fw)
    {
        Int32 kbH = _searchKeyboardOpen ? LiteUiPrimitives.KeyboardHeight(fb, showSuggestions: false) : 0;
        Int32 appBarH = _searchKeyboardOpen ? 0 : LumuiChrome.AppBarHeight(fb);
        Int32 clipTop = barH;
        Int32 listBottom = fb.Height - navH - kbH - appBarH;
        Int32 viewH = Math.Max(1, listBottom - clipTop);

        fb.SetClip(0, clipTop, fb.Width, listBottom);
        Int32 startY = clipTop - _scrollPx;
        Int32 y = LumuiChrome.DrawPageHeader(fb, hits, th, startY, "DIRECTORY", "People", clipTopMinY: clipTop);
        y = LumuiChrome.DrawPivotHeader(fb, hits, th, y, ["All", "Favorites"], _tab, LiteAction.PeopleTab, clipTopMinY: clipTop, clipBotMaxY: listBottom);

        // Clean tappable search field (keyboard opens ONLY when tapped; scrolls with full page!)
        Int32 searchH = fb.Sc(40);
        Int32 searchHitStart = hits.Count;
        fb.FillRect(pad, y, fw, searchH, th.Surface);
        fb.StrokeRect(pad, y, fw, searchH, fb.Sc(1.0f), _searchKeyboardOpen ? th.Accent : th.Hairline);
        fb.DrawGlyphCentered(pad + fb.Sc(18), y + (searchH / 2), LumuiDesignTokens.Glyphs.Search, fb.Sc(13), 3, th.Ink2);
        String searchDisp = String.IsNullOrEmpty(_searchQuery)
            ? (_searchKeyboardOpen ? "|" : "Search people")
            : (_searchKeyboardOpen ? $"{_searchQuery}|" : _searchQuery);
        fb.DrawText(pad + fb.Sc(36), y + fb.Sc(25), searchDisp, fb.Sc(14), 0, String.IsNullOrEmpty(_searchQuery) ? th.Ink2 : th.Ink, fw - fb.Sc(74));
        LiteUiPrimitives.AddHit(fb, hits, pad, y, fw - fb.Sc(36), searchH, LiteAction.PeopleFocusSearch);

        if (!String.IsNullOrEmpty(_searchQuery))
        {
            fb.DrawGlyphCentered(pad + fw - fb.Sc(18), y + (searchH / 2), LumuiDesignTokens.Glyphs.Close, fb.Sc(13), 4, th.Ink2);
            LiteUiPrimitives.AddHit(fb, hits, pad + fw - fb.Sc(36), y, fb.Sc(36), searchH, LiteAction.PeopleClearSearch);
        }

        LumuiChrome.ClampRecentHits(hits, searchHitStart, clipTop, listBottom);
        y += searchH + fb.Sc(12);

        List<LumosContactRecord> filtered = GetFilteredContacts();
        if (filtered.Count == 0)
        {
            _contentH = 0;
            _viewH = viewH;
            _scrollPx = 0;
            fb.ResetClip();
            String emptyTitle = _tab == 1 ? "No favorite contacts" : (String.IsNullOrEmpty(_searchQuery) ? "No contacts yet" : "No matching contacts");
            LumuiChrome.DrawEmptyState(fb, hits, th, Math.Max(clipTop, y), listBottom, LumuiDesignTokens.Glyphs.User, emptyTitle);
        }
        else
        {
            Int32 rowH = fb.Sc(62);
            Int32 ry = y;
            Char lastLetter = '\0';

            for (Int32 i = 0; i < filtered.Count; i++)
            {
                LumosContactRecord c = filtered[i];
                Char letter = c.Name.Length > 0 && Char.IsLetter(c.Name[0]) ? Char.ToUpperInvariant(c.Name[0]) : '#';
                if (letter != lastLetter)
                {
                    lastLetter = letter;
                    Int32 hdrH = fb.Sc(24);
                    if (ry + hdrH >= clipTop && ry <= listBottom)
                    {
                        fb.DrawText(pad, ry + fb.Sc(17), letter.ToString(), fb.Sc(12), 1, th.InkAccent, fb.Sc(28));
                        fb.FillRect(pad + fb.Sc(22), ry + fb.Sc(13), fw - fb.Sc(22), 1, th.Hairline);
                    }

                    ry += hdrH + fb.Sc(4);
                }

                if (ry + rowH >= clipTop && ry <= listBottom)
                {
                    fb.FillRect(pad, ry, fw, rowH, th.Surface);

                    // Crisp square monogram tile
                    Int32 avSz = fb.Sc(42);
                    Int32 avY = ry + ((rowH - avSz) / 2);
                    fb.FillRect(pad + fb.Sc(10), avY, avSz, avSz, AvatarColorFor(c.Name, th.Accent));
                    String initials = MakeInitials(c.Name);
                    Int32 iw = fb.MeasureText(initials, fb.Sc(15), 1);
                    fb.DrawText(pad + fb.Sc(10) + ((avSz - iw) / 2), avY + fb.Sc(27), initials, fb.Sc(15), 1, FramebufferCanvas.Hex(0xFFFFFF), avSz);

                    Int32 tx = pad + fb.Sc(64);
                    Int32 tw = fw - fb.Sc(96);
                    fb.DrawText(tx, ry + fb.Sc(26), c.Name, fb.Sc(15.5f), 1, th.Ink, tw);
                    String sub = !String.IsNullOrEmpty(c.Phone) ? c.Phone : (!String.IsNullOrEmpty(c.Email) ? c.Email : c.Company);
                    if (!String.IsNullOrEmpty(sub))
                    {
                        fb.DrawText(tx, ry + fb.Sc(47), sub, fb.Sc(12), 0, th.Ink2, tw);
                    }

                    if (c.IsFavorite)
                    {
                        fb.DrawGlyphCentered(pad + fw - fb.Sc(20), ry + (rowH / 2), LumuiDesignTokens.Glyphs.Star, fb.Sc(13), 4, th.Accent);
                    }

                    Int32 ht = Math.Max(clipTop, ry);
                    Int32 hb = Math.Min(listBottom, ry + rowH);
                    if (hb > ht) LiteUiPrimitives.AddHit(fb, hits, pad, ht, fw, hb - ht, LiteAction.PeopleSelect, 0, c.Id);
                }

                ry += rowH + fb.Sc(6);
            }

            _contentH = Math.Max(0, (ry - startY) + fb.Sc(10));
            _viewH = viewH;
            LumuiChrome.DrawScrollbar(fb, th, clipTop, listBottom, _contentH, _scrollPx);
            fb.ResetClip();
        }

        if (_searchKeyboardOpen)
        {
            LiteUiPrimitives.DrawWp75Keyboard(fb, hits, th, fb.Height - navH - kbH, _rt.Display.KeyboardLayer, LiteUiPrimitives.LangNames[_rt.Display.LanguageIndex], suggestions: null, kbState: _rt.Display.KeyboardInteraction);
        }
        else
        {
            LumuiAppBarSpec spec = new(
                Actions:
                [
                    new LumuiAppBarActionSpec("add", LumuiDesignTokens.Glyphs.Plus, "Add"),
                    new LumuiAppBarActionSpec("favs", LumuiDesignTokens.Glyphs.Star, "Favorites", IsActive: _tab == 1),
                    new LumuiAppBarActionSpec("search", LumuiDesignTokens.Glyphs.Search, "Search")
                ],
                MenuItems:
                [
                    new LumuiAppBarMenuItemSpec("all", "Show all people", LumuiDesignTokens.Glyphs.User, $"{_contacts.Count}"),
                    new LumuiAppBarMenuItemSpec("new_fav", "Add favorite contact", LumuiDesignTokens.Glyphs.Plus)
                ]);

            LumuiChrome.DrawAppBarFromSpec(
                fb,
                hits,
                th,
                navH,
                spec,
                _overflowOpen,
                id => id switch
                {
                    "add" or "new_fav" => (LiteAction.PeopleNew, 0, null),
                    "favs" => (LiteAction.PeopleTab, _tab == 1 ? 0 : 1, null),
                    "all" => (LiteAction.PeopleTab, 0, null),
                    "search" => (LiteAction.PeopleFocusSearch, 0, null),
                    _ => (LiteAction.None, 0, null)
                });
        }
    }

    private void RenderDetail(FramebufferCanvas fb, List<HitBox> hits, LiteTheme th, Int32 barH, Int32 navH, Int32 pad, Int32 fw)
    {
        LumosContactRecord? c = FindSelected();
        if (c is null)
        {
            _selectedId = null;
            return;
        }

        Int32 y = LumuiChrome.DrawPageHeader(
            fb, hits, th, barH,
            c.IsFavorite ? "FAVORITE" : "CONTACT",
            c.Name,
            navAction: LiteAction.PeopleBack,
            navGlyph: LumuiDesignTokens.Glyphs.ArrowLeft);

        // Hero identity banner with monogram tile
        Int32 heroH = fb.Sc(84);
        fb.FillRect(pad, y, fw, heroH, th.Surface);
        Int32 avSz = fb.Sc(60);
        Int32 avY = y + ((heroH - avSz) / 2);
        fb.FillRect(pad + fb.Sc(12), avY, avSz, avSz, AvatarColorFor(c.Name, th.Accent));
        String initials = MakeInitials(c.Name);
        Int32 iw = fb.MeasureText(initials, fb.Sc(22), 1);
        fb.DrawText(pad + fb.Sc(12) + ((avSz - iw) / 2), avY + fb.Sc(39), initials, fb.Sc(22), 1, FramebufferCanvas.Hex(0xFFFFFF), avSz);

        Int32 tx = pad + fb.Sc(86);
        fb.DrawText(tx, y + fb.Sc(34), c.Name, fb.Sc(19), 2, th.Ink, fw - fb.Sc(100));
        fb.DrawText(tx, y + fb.Sc(58), String.IsNullOrEmpty(c.Company) ? "Local contact" : c.Company, fb.Sc(13), 0, th.Ink2, fw - fb.Sc(100));
        y += heroH + fb.Sc(16);

        y = DrawContactInfoRow(fb, th, pad, y, fw, LumuiDesignTokens.Glyphs.Phone, "PHONE", String.IsNullOrEmpty(c.Phone) ? "Not set" : c.Phone);
        y = DrawContactInfoRow(fb, th, pad, y, fw, LumuiDesignTokens.Glyphs.Envelope, "EMAIL", String.IsNullOrEmpty(c.Email) ? "Not set" : c.Email);
        y = DrawContactInfoRow(fb, th, pad, y, fw, LumuiDesignTokens.Glyphs.StickyNote, "NOTES", String.IsNullOrEmpty(c.Notes) ? "None" : c.Notes);

        LumuiAppBarSpec spec = new(
            Actions:
            [
                new LumuiAppBarActionSpec("edit", LumuiDesignTokens.Glyphs.Pen, "Edit"),
                new LumuiAppBarActionSpec("fav", LumuiDesignTokens.Glyphs.Star, c.IsFavorite ? "Unfavorite" : "Favorite", IsActive: c.IsFavorite),
                new LumuiAppBarActionSpec("delete", LumuiDesignTokens.Glyphs.Trash, "Delete")
            ]);

        LumuiChrome.DrawAppBarFromSpec(
            fb,
            hits,
            th,
            navH,
            spec,
            _overflowOpen,
            id => id switch
            {
                "edit" => (LiteAction.PeopleEdit, 0, null),
                "fav" => (LiteAction.PeopleToggleFavorite, 0, null),
                "delete" => (LiteAction.PeopleDeleteRequest, 0, null),
                _ => (LiteAction.None, 0, null)
            });
    }

    private void RenderEditor(FramebufferCanvas fb, List<HitBox> hits, LiteTheme th, Int32 barH, Int32 navH, Int32 pad, Int32 fw)
    {
        String title = String.IsNullOrEmpty(_editingId) ? "New contact" : "Edit contact";
        Int32 y = LumuiChrome.DrawPageHeader(
            fb, hits, th, barH,
            "PEOPLE",
            title,
            navAction: LiteAction.PeopleBack,
            navGlyph: LumuiDesignTokens.Glyphs.Close);

        Int32 kbH = _editorKeyboardOpen ? LiteUiPrimitives.KeyboardHeight(fb, showSuggestions: false) : 0;
        Int32 fieldH = fb.Sc(46);
        Int32 gap = fb.Sc(8);

        y = DrawInputField(fb, hits, th, pad, y, fw, fieldH, "NAME", _draftName, "Full name", 0) + gap;
        y = DrawInputField(fb, hits, th, pad, y, fw, fieldH, "PHONE", _draftPhone, "+1 555 0100", 1) + gap;
        y = DrawInputField(fb, hits, th, pad, y, fw, fieldH, "EMAIL", _draftEmail, "name@example.com", 2) + gap;
        y = DrawInputField(fb, hits, th, pad, y, fw, fieldH, "COMPANY", _draftCompany, "Organization", 3) + gap;
        _ = DrawInputField(fb, hits, th, pad, y, fw, fieldH, "NOTES", _draftNotes, "Optional notes", 4);

        if (_editorKeyboardOpen)
        {
            LiteUiPrimitives.DrawWp75Keyboard(fb, hits, th, fb.Height - navH - kbH, _rt.Display.KeyboardLayer, LiteUiPrimitives.LangNames[_rt.Display.LanguageIndex], suggestions: null, kbState: _rt.Display.KeyboardInteraction);
        }
        else
        {
            LumuiAppBarSpec spec = new(
                Actions:
                [
                    new LumuiAppBarActionSpec("save", LumuiDesignTokens.Glyphs.Check, "Save", Enabled: !String.IsNullOrWhiteSpace(_draftName)),
                    new LumuiAppBarActionSpec("cancel", LumuiDesignTokens.Glyphs.Close, "Cancel")
                ]);

            LumuiChrome.DrawAppBarFromSpec(
                fb,
                hits,
                th,
                navH,
                spec,
                overflowOpen: false,
                id => id switch
                {
                    "save" => (LiteAction.PeopleSave, 0, null),
                    "cancel" => (LiteAction.PeopleBack, 0, null),
                    _ => (LiteAction.None, 0, null)
                });
        }
    }

    private Int32 DrawInputField(
        FramebufferCanvas fb,
        List<HitBox> hits,
        LiteTheme th,
        Int32 x,
        Int32 y,
        Int32 w,
        Int32 h,
        String label,
        String value,
        String placeholder,
        Int32 fieldIdx)
    {
        Boolean focused = _editorKeyboardOpen && _editorFocusField == fieldIdx;
        fb.FillRect(x, y, w, h, th.Surface);
        fb.StrokeRect(x, y, w, h, fb.Sc(focused ? 1.6f : 1.0f), focused ? th.Accent : th.Hairline);
        fb.DrawText(x + fb.Sc(12), y + fb.Sc(15), LumuiText.Eyebrow(label), fb.Sc(9.0f), 1, focused ? th.InkAccent : th.Ink2, w - fb.Sc(24));

        String shown = String.IsNullOrEmpty(value)
            ? (focused ? "|" : placeholder)
            : (focused ? $"{value}|" : value);
        UInt32 valCol = String.IsNullOrEmpty(value) && !focused ? th.Ink2 : th.Ink;
        fb.DrawText(x + fb.Sc(12), y + fb.Sc(36), shown, fb.Sc(14.5f), 0, valCol, w - fb.Sc(24));
        LiteUiPrimitives.AddHit(fb, hits, x, y, w, h, LiteAction.PeopleFocusField, fieldIdx);
        return y + h;
    }

    private static Int32 DrawContactInfoRow(FramebufferCanvas fb, LiteTheme th, Int32 x, Int32 y, Int32 w, Int32 glyph, String kicker, String value)
    {
        Int32 h = fb.Sc(58);
        fb.FillRect(x, y, w, h, th.Surface);
        fb.DrawGlyphCentered(x + fb.Sc(22), y + (h / 2), glyph, fb.Sc(15), 3, th.Ink2);
        fb.DrawText(x + fb.Sc(46), y + fb.Sc(21), LumuiText.Eyebrow(kicker), fb.Sc(9.5f), 1, th.Ink2, w - fb.Sc(60));
        fb.DrawText(x + fb.Sc(46), y + fb.Sc(44), value, fb.Sc(15), 0, th.Ink, w - fb.Sc(60));
        return y + h + fb.Sc(8);
    }

    private void AppendTypedText(String text)
    {
        if (_editorOpen)
        {
            switch (_editorFocusField)
            {
                case 0: if (_draftName.Length < 48) _draftName += text; break;
                case 1: if (_draftPhone.Length < 28) _draftPhone += text; break;
                case 2: if (_draftEmail.Length < 64) _draftEmail += text; break;
                case 3: if (_draftCompany.Length < 48) _draftCompany += text; break;
                case 4: if (_draftNotes.Length < 120) _draftNotes += text; break;
            }
        }
        else if (_searchKeyboardOpen && _searchQuery.Length < 32)
        {
            _searchQuery += text;
            _scrollPx = 0;
        }
    }

    private void BackspaceTypedText()
    {
        if (_editorOpen)
        {
            switch (_editorFocusField)
            {
                case 0: if (_draftName.Length > 0) _draftName = _draftName[..^1]; break;
                case 1: if (_draftPhone.Length > 0) _draftPhone = _draftPhone[..^1]; break;
                case 2: if (_draftEmail.Length > 0) _draftEmail = _draftEmail[..^1]; break;
                case 3: if (_draftCompany.Length > 0) _draftCompany = _draftCompany[..^1]; break;
                case 4: if (_draftNotes.Length > 0) _draftNotes = _draftNotes[..^1]; break;
            }
        }
        else if (_searchKeyboardOpen && _searchQuery.Length > 0)
        {
            _searchQuery = _searchQuery[..^1];
            _scrollPx = 0;
        }
    }

    private void SaveEditorDraft()
    {
        String name = Sanitize(_draftName);
        if (String.IsNullOrEmpty(name))
        {
            return;
        }

        String id = String.IsNullOrEmpty(_editingId)
            ? $"c_{DateTime.UtcNow:yyyyMMddHHmmssfff}"
            : _editingId;

        LumosContactRecord rec = new(
            Id: id,
            Name: name,
            Phone: Sanitize(_draftPhone),
            Email: Sanitize(_draftEmail),
            Company: Sanitize(_draftCompany),
            Notes: Sanitize(_draftNotes),
            IsFavorite: _draftFavorite);

        Int32 idx = _contacts.FindIndex(c => c.Id.Equals(id, StringComparison.Ordinal));
        if (idx >= 0)
        {
            _contacts[idx] = rec;
        }
        else
        {
            _contacts.Add(rec);
        }

        SortContacts();
        SaveContacts();
        _selectedId = id;
        _editorOpen = false;
    }

    private LumosContactRecord? FindSelected()
    {
        if (String.IsNullOrEmpty(_selectedId)) return null;
        return _contacts.Find(c => c.Id.Equals(_selectedId, StringComparison.Ordinal));
    }

    private List<LumosContactRecord> GetFilteredContacts()
    {
        List<LumosContactRecord> res = [];
        String q = _searchQuery.Trim();
        for (Int32 i = 0; i < _contacts.Count; i++)
        {
            LumosContactRecord c = _contacts[i];
            if (_tab == 1 && !c.IsFavorite) continue;
            if (!String.IsNullOrEmpty(q) &&
                !c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !c.Phone.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !c.Email.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !c.Company.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            res.Add(c);
        }

        return res;
    }

    private void LoadContacts()
    {
        _contacts.Clear();
        try
        {
            if (!File.Exists(StorePath)) return;
            String[] lines = File.ReadAllLines(StorePath, Encoding.UTF8);
            for (Int32 i = 0; i < lines.Length; i++)
            {
                String[] p = lines[i].Split('|');
                if (p.Length < 7) continue;
                String id = p[0].Trim();
                String name = p[1].Trim();
                if (String.IsNullOrEmpty(id) || String.IsNullOrEmpty(name)) continue;
                _contacts.Add(new LumosContactRecord(
                    Id: id,
                    Name: name,
                    Phone: p[2].Trim(),
                    Email: p[3].Trim(),
                    Company: p[4].Trim(),
                    Notes: p[5].Trim(),
                    IsFavorite: p[6].Trim() == "1"));
            }

            SortContacts();
        }
        catch
        {
            // Ignore unreadable contacts file.
        }
    }

    private void SaveContacts()
    {
        try
        {
            Directory.CreateDirectory("/data/lumos");
            StringBuilder sb = new();
            for (Int32 i = 0; i < _contacts.Count; i++)
            {
                LumosContactRecord c = _contacts[i];
                sb.Append(c.Id).Append('|')
                  .Append(Sanitize(c.Name)).Append('|')
                  .Append(Sanitize(c.Phone)).Append('|')
                  .Append(Sanitize(c.Email)).Append('|')
                  .Append(Sanitize(c.Company)).Append('|')
                  .Append(Sanitize(c.Notes)).Append('|')
                  .Append(c.IsFavorite ? '1' : '0').Append('\n');
            }

            File.WriteAllText(StorePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch
        {
            // Ignore outside writable /data.
        }
    }

    private void SortContacts()
    {
        _contacts.Sort((a, b) => String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static String Sanitize(String s) => s.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static String MakeInitials(String name)
    {
        String[] parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        if (parts.Length == 1) return parts[0].Length >= 2 ? parts[0][..2].ToUpperInvariant() : parts[0].ToUpperInvariant();
        return $"{Char.ToUpperInvariant(parts[0][0])}{Char.ToUpperInvariant(parts[^1][0])}";
    }

    private static UInt32 AvatarColorFor(String name, UInt32 accent)
    {
        UInt32[] palette =
        [
            accent,
            FramebufferCanvas.Hex(0x0F6E8C),
            FramebufferCanvas.Hex(0x1F6E58),
            FramebufferCanvas.Hex(0x2058B8),
            FramebufferCanvas.Hex(0x8C4A1E),
            FramebufferCanvas.Hex(0x52457A)
        ];

        Int32 hash = 0;
        for (Int32 i = 0; i < name.Length; i++)
        {
            hash = ((hash * 31) + name[i]) & 0x7FFFFFFF;
        }

        return palette[hash % palette.Length];
    }
}
