using Godot;
using Godot.Collections;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class PlaylistCreator : Control
{
    [Export]
    Dictionary DefaultPlaylistSettings = new()
    {
        {"delay", 60 },
        {"mode", "timer" },
        {"order", "random" },
        {"transition", "0" },
        {"transitiontime", 1500 },
        {"updateonpause", false },
        {"videosequence", false }
    };

    [Export]
    MenuButton AddRuleButton;
    [Export]
    HBoxContainer WallpaperCarousel;
    [Export]
    SaveAsPopup SaveAsPopup;
    [Export]
    FileDialog FileDialog;

    [Export]
    Label TagsLabel;

    [Export]
    VBoxContainer TagNameContainer;
    [Export]
    HBoxContainer QueryContainer;

    [Export]
    TabBar TabBar;

    [Export]
    PackedScene TagLabelScene;
    [Export]
    PackedScene FilterRuleScene;

    private int lastSelectedTab = 0;
    private int queryBoxOffset;
    private List<Tag> tagsList = [];

    public override void _Ready()
    {
        AddRuleButton.GetPopup().IdPressed += OnAddRulePressed;
        foreach (var tag in Globals.GetTagsEnumerator())
        {
            var node = TagLabelScene.Instantiate<Control>();
            var label = node.GetNode<Label>("Label");
            label.Text = tag.Name;
            var col = tag.Colour;
            node.SelfModulate = col;
            var brightness = 0.2126 * col.R + 0.7152 * col.G + 0.0722 * col.B;
            if (brightness > 0.5)
            {
                label.AddThemeColorOverride("font_color", new Color(0,0,0));
            }
            TagNameContainer.AddChild(node);
            tagsList.Add(tag);
        }
        TagNameContainer.ItemRectChanged += () =>
        {
            TagsLabel.CustomMinimumSize = new Vector2(TagNameContainer.Size.X, 0);
        };
        queryBoxOffset = QueryContainer.GetChildCount();
        SaveAsPopup.SaveButton.Pressed += OnSaveAsPopupPressed;
        FileDialog.FileSelected += OnFileSelected;
    }

    private void OnBackPressed()
    {
        Hide();
    }

    private void OnOpenPressed()
    {
        FileDialog.Popup();
    }

    private void OnFileSelected(string path)
    {
        try
        {
            var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            string json = file.GetAsText();
            file.Close();
            var parsed = Json.ParseString(json).AsGodotDictionary();
            var filters = GetFilterListFromLoadedStructure(parsed["filter"].AsGodotArray<Dictionary>());
            foreach ((RuleSymbol rule, HashSet<Tag> tags) in filters)
            {
                var filter = AddRule((long)rule);
                filter.SetTags(tags);
            }
            SaveAsPopup.LineEdit.Text = parsed["name"].AsString();
        }
        catch (Exception ex)
        {
            GD.PrintErr(ex);
        }
        finally
        {
            RefreshPreview();
        }
    }

    private void OnSaveAsPressed()
    {
        SaveAsPopup.Popup();
    }

    private void OnSaveAsPopupPressed()
    {
        string name = SaveAsPopup.LineEdit.Text;

        List<(RuleSymbol, HashSet<Tag>)> filterList = CollectFilter();

        var filtersRecord = GetJsonConvertibleFilterList(filterList);
        Dictionary toSave = new() { { "name", name }, { "filter", filtersRecord } };
        ToolsDataManager.SavePlaylistFilter(toSave);

        if (!SaveAsPopup.AddToEngineCheckBox.ButtonPressed)
        {
            return;
        }

        try
        {
            var operations = ParseFilter(filterList);
            var wallpapers = FilterWallpapers(operations);
            if (wallpapers.Count == 0)
            {
                throw new Exception("Playlist was empty");
            }

            var playlist = GetPlaylistDict(name, wallpapers);
            ToolsDataManager.BackupPreferences();
            UpdatePrefs(name, playlist);
            var json = Json.Stringify(Globals.Preferences, indent: "\t");
            using var file = FileAccess.Open(WELoader.GetPrefsPath(), FileAccess.ModeFlags.Write);
            file.StoreString(json);
            GD.Print("Saved to wallpaper engine config");

            SaveAsPopup.Hide();
        }
        catch (Exception ex)
        {
            GD.PrintErr(ex.Message);
            return;
        }
    }

    private Array<Dictionary> GetJsonConvertibleFilterList(List<(RuleSymbol, HashSet<Tag>)> filterList)
    {
        Array<Dictionary> res = [];
        foreach (var (symbol, tags) in filterList)
        {
            Dictionary rule = [];
            rule["symbol"] = Enum.GetName(symbol);
            Array<string> tagIdentifiers = [];
            foreach (var tag in tags)
            {
                tagIdentifiers.Add(tag.GetUniqueName());
            }
            rule["tags"] = tagIdentifiers;
            res.Add(rule);
        }

        return res;
    }

    private List<(RuleSymbol, HashSet<Tag>)> GetFilterListFromLoadedStructure(Array<Dictionary> loaded)
    {
        List<(RuleSymbol, HashSet<Tag>)> res = [];
        foreach (var dict in loaded)
        {
            RuleSymbol symbol = Enum.Parse<RuleSymbol>(dict["symbol"].AsString());
            HashSet<Tag> tags = [];
            foreach (var tag in dict["tags"].AsGodotArray())
            {
                var parsed = Tag.FromString(tag.AsString());
                if (parsed is null) {
                    continue;
                }
                tags.Add(parsed);
            }
            res.Add((symbol, tags));
        }
        return res;
    }

    /// <summary>
    /// Update the global user preferences object with the provided playlist
    /// </summary>
    /// <param name="playlistName"></param>
    /// <param name="playlist"></param>
    private static void UpdatePrefs(string playlistName, Dictionary playlist)
    {
        Godot.Collections.Array prefsPlaylists = Globals.LoadFromUntrustworthyDict(Globals.Preferences, [Globals.UserName, "general", "playlists"]).AsGodotArray();
        foreach (var existingPlaylist in prefsPlaylists)
        {
            if (existingPlaylist.AsGodotDictionary()["name"].AsString().Equals(playlistName))
            {
                prefsPlaylists.Remove(existingPlaylist);
                GD.Print("Overwriting existing playlist...");
                break;
            }
        }
        prefsPlaylists.Add(playlist);
    }

    public Dictionary GetPlaylistDict(string name, List<WallpaperInfo> wallpapers)
    {
        Array<string> files = [];
        foreach (var wallpaper in wallpapers)
        {
            string playlistFile;
            switch (wallpaper.WallpaperType) {
                case WallpaperType.Scene:
                    string originalFileName = wallpaper.WEData["file"].ToString();
                    if (!FileAccess.FileExists(wallpaper.FullPath + "/" + originalFileName))
                    {
                        playlistFile = originalFileName[..originalFileName.LastIndexOf('.')] + ".pkg";
                    }
                    else
                    {
                        playlistFile = originalFileName;
                    }
                    break;
                case WallpaperType.Video:
                    playlistFile = wallpaper.WEData["file"].ToString();
                    break;
                case WallpaperType.Preset:
                    playlistFile = "project.json";
                    break;
                default:
                    continue;
            }
            string fileName = wallpaper.FullPath + "/" + playlistFile;
            files.Add(fileName);
        }
        return new Dictionary()
        {
            {"items", files},
            {"name", name},
            {"settings", DefaultPlaylistSettings }
        };
    }

    private List<WallpaperInfo> FilterWallpapers(List<Func<Stack<bool>, HashSet<Tag>, bool>> operations, int max = 0)
    {
        List<WallpaperInfo> filtered = [];
        foreach (var wallpaper in Globals.LoadedWallpapers)
        {
            Stack<bool> results = [];
            foreach (var operation in operations)
            {
                results.Push(operation.Invoke(results, wallpaper.Tags));
            }
            if (results.Count != 1)
            {
                throw new ArgumentException("Filter was invalid");
            }
            if (results.Pop())
            {
                filtered.Add(wallpaper);
            }
            if (max > 0 && filtered.Count == max)
            {
                break;
            }
        }
        return filtered;
    }

    public void OnAddRulePressed(long id)
    {
        AddRule(id);
        RefreshPreview();
    }

    private FilterRule AddRule(long id)
    {
        switch (id)
        {
            case 0:
                return AddRuleWithCheckboxes(RuleSymbol.Any, "ANY");
            case 1:
                return AddRuleWithCheckboxes(RuleSymbol.All, "ALL");
            case 2:
                return AddRule(RuleSymbol.Not, "NOT");
            case 3:
                return AddRule(RuleSymbol.And, "AND");
            case 4:
                return AddRule(RuleSymbol.Or, "OR");
            case 5:
                return AddRule(RuleSymbol.OpenBracket, "(");
            case 6:
                return AddRule(RuleSymbol.CloseBracket, ")");
            default:
                throw new NotImplementedException();
        }
    }

    private void RefreshPreview()
    {
        List<(RuleSymbol, HashSet<Tag>)> filterList = CollectFilter();

        try
        {
            var operations = ParseFilter(filterList);
            var filtered = FilterWallpapers(operations, 3);
            foreach (var node in WallpaperCarousel.GetChildren())
            {
                node.QueueFree();
            }
            foreach (var wallpaper in filtered)
            {
                TextureRect preview = new();
                preview.Texture = Globals.LoadedWallpaperTextures[wallpaper.Title];
                preview.ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional;
                preview.CustomMinimumSize = new Vector2(0, 256);
                WallpaperCarousel.AddChild(preview);
            }
        }
        catch (Exception ex)
        {
            GD.Print(ex.Message);
        }
    }

    private List<(RuleSymbol, HashSet<Tag>)> CollectFilter()
    {
        List<(RuleSymbol, HashSet<Tag>)> filterList = [];
        for (int i = queryBoxOffset; i < QueryContainer.GetChildCount(); i++)
        {
            FilterRule rule = QueryContainer.GetChild<FilterRule>(i);
            HashSet<Tag> tags = [];
            if (rule.Rule == RuleSymbol.Any || rule.Rule == RuleSymbol.All)
            {
                tags = rule.GetCheckedTags();
            }
            filterList.Add((rule.Rule, tags));
        }

        return filterList;
    }

    /// <summary>
    /// Logical operators for tag membership in the playlist.
    /// <para/>
    /// <b>Warning:</b> Enum names are saved to JSON, do not change!
    /// </summary>
    public enum RuleSymbol
    {
        Any,
        All,
        // In order of precedence
        Not,
        And,
        Or,
        OpenBracket,
        CloseBracket
    }

    private FilterRule AddRuleWithCheckboxes(RuleSymbol symbol, string display)
    {
        TabBar.AddTab(display);

        FilterRule rule = FilterRuleScene.Instantiate<FilterRule>();
        rule.SetupRuleWithCheckboxes(symbol, tagsList, TabBar.GetTabRect(TabBar.TabCount - 1).Size.X);
        rule.DeletePressed += () => OnDeletePressed(rule);
        rule.TagsStateChanged += RefreshPreview;
        QueryContainer.AddChild(rule);
        return rule;
    }

    private FilterRule AddRule(RuleSymbol symbol, string display)
    {
        TabBar.AddTab(display);

        FilterRule rule = FilterRuleScene.Instantiate<FilterRule>();
        rule.SetupRuleWithoutCheckboxes(symbol, TabBar.GetTabRect(TabBar.TabCount - 1).Size.X);
        rule.DeletePressed += () => OnDeletePressed(rule);
        QueryContainer.AddChild(rule);
        return rule;
    }

    private void OnDeletePressed(FilterRule source)
    {
        TabBar.RemoveTab(source.GetIndex() - 1);
        source.QueueFree();
    }

    private void OnTabSelected(int index)
    {
        lastSelectedTab = index;
    }

    private void OnActiveTabRearranged(int to)
    {
        var rule = QueryContainer.GetChild<Control>(lastSelectedTab + 1);
        rule.GetParent().MoveChild(rule, to + 1);
    }

    private List<Func<Stack<bool>, HashSet<Tag>, bool>> ParseFilter(List<(RuleSymbol, HashSet<Tag>)> symbols)
    {
        // https://en.wikipedia.org/wiki/Shunting_yard_algorithm#The_algorithm_in_detail

        Stack<(RuleSymbol op, Func<Stack<bool>, HashSet<Tag>, bool> fn)> operatorStack = [];
        List<Func<Stack<bool>, HashSet<Tag>, bool>> output = [];
        int resultSize = 0; // To check that the operations actually result in a final answer

        foreach (var (symbol, filter) in symbols)
        {
            // Functions with constant results, so I count them as literals
            if (symbol == RuleSymbol.Any || symbol == RuleSymbol.All)
            {
                var fn = GetFunction(symbol, filter);
                output.Add(fn);
                resultSize++;
            }
            // Operators
            else if (symbol == RuleSymbol.Not || symbol == RuleSymbol.And || symbol == RuleSymbol.Or)
            {
                var fn = GetFunction(symbol, filter);
                while (operatorStack.Count > 0 && operatorStack.Peek().op != RuleSymbol.OpenBracket && operatorStack.Peek().op < symbol) {
                    output.Add(operatorStack.Pop().fn);
                }
                operatorStack.Push((symbol, fn));
                if (symbol != RuleSymbol.Not)
                {
                    resultSize--;
                }
            } 
            else if (symbol == RuleSymbol.OpenBracket)
            {
                operatorStack.Push((symbol, null));
            }
            else if (symbol == RuleSymbol.CloseBracket) 
            {
                /* If the stack runs out without finding a left parenthesis, then there are mismatched parentheses. */
                while (operatorStack.Count > 0 && operatorStack.Peek().op != RuleSymbol.OpenBracket) { output.Add(operatorStack.Pop().fn); }
                if (operatorStack.Count == 0)
                {
                    throw new ArgumentException("Unbalanced braces");
                }
                operatorStack.Pop();
            }
        }
        while (operatorStack.Count > 0)
        {
            /* If the operator token on the top of the stack is a parenthesis, then there are mismatched parentheses. */
            if (operatorStack.Peek().op == RuleSymbol.CloseBracket || operatorStack.Peek().op == RuleSymbol.OpenBracket)
            {
                throw new ArgumentException("Unbalanced braces");
            }
            output.Add(operatorStack.Pop().fn);
        }
        if (resultSize != 1)
        {
            throw new ArgumentException("Operation does not produce a result");
        }

        return output;
    }

    private static Func<Stack<bool>, HashSet<Tag>, bool> GetFunction(RuleSymbol symbol, HashSet<Tag> filter)
    {
        return symbol switch
        {
            RuleSymbol.Any => (Stack<bool> stack, HashSet<Tag> tags) =>
                {
                    return filter.Intersect(tags).Any();
                }
            ,
            RuleSymbol.All => (Stack<bool> stack, HashSet<Tag> tags) =>
                {
                    return filter.Intersect(tags).Count() == filter.Count;
                }
            ,
            RuleSymbol.And => (Stack<bool> stack, HashSet<Tag> tags) =>
                {
                    return stack.Pop() & stack.Pop();
                }
            ,
            RuleSymbol.Or => (Stack<bool> stack, HashSet<Tag> tags) =>
                {
                    return stack.Pop() | stack.Pop();
                }
            ,
            RuleSymbol.Not => (Stack<bool> stack, HashSet<Tag> tags) =>
                {
                    return !stack.Pop();
                }
            ,
            _ => throw new ArgumentException("Input symbol was not a function"),
        };
    }
}
