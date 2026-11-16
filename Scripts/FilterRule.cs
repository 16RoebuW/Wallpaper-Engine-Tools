using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class FilterRule : Container
{
    [Export]
    PackedScene TagToggleScene;
    [Export]
    PackedScene AllButtonScene;
    [Export]
    PackedScene NoneButtonScene;
    [Export]
    PackedScene DeleteButtonScene;
    [Export]
    PackedScene ButtonSpacerScene;

    public PlaylistCreator.RuleSymbol Rule;

    [Signal]
    public delegate void DeletePressedEventHandler();
    [Signal]
    public delegate void TagsStateChangedEventHandler();

    Dictionary<Tag, CheckBox> tagBoxes;
    int checkboxStartIndex = 0;

    public void SetupRuleWithoutCheckboxes(PlaylistCreator.RuleSymbol symbol, float width)
    {
        var spacer = ButtonSpacerScene.Instantiate<Control>();
        AddChild(spacer);
        var delButton = DeleteButtonScene.Instantiate<BaseButton>();
        delButton.Pressed += () => { EmitSignal(SignalName.DeletePressed); };
        AddChild(delButton);
        checkboxStartIndex = GetChildCount();

        Rule = symbol;
        CustomMinimumSize = new Vector2(width, 0);
    }

    public void SetupRuleWithCheckboxes(PlaylistCreator.RuleSymbol symbol, List<Tag> tags, float width)
    {
        var allButton = AllButtonScene.Instantiate<BaseButton>();
        allButton.Pressed += OnAllPressed;
        AddChild(allButton);
        var noneButton = NoneButtonScene.Instantiate<BaseButton>();
        noneButton.Pressed += OnNonePressed;
        AddChild(noneButton);
        var delButton = DeleteButtonScene.Instantiate<BaseButton>();
        delButton.Pressed += () => { EmitSignal(SignalName.DeletePressed); };
        AddChild(delButton);
        checkboxStartIndex = GetChildCount();

        tagBoxes = [];

        foreach (var tag in tags)
        {
            var boxContainer = TagToggleScene.Instantiate<PanelContainer>();
            boxContainer.SelfModulate = tag.Colour;
            //tagNameContainer.ItemRectChanged += () => boxContainer.CustomMinimumSize = new Vector2(0, tagNameContainer.Size.Y);
            var box = boxContainer.GetNode<CheckBox>("CheckBox");
            box.Toggled += (toggledOn) => CheckBoxToggled(toggledOn);
            tagBoxes.Add(tag, box);
            AddChild(boxContainer);
        }

        Rule = symbol;
        CustomMinimumSize = new Vector2(width, 0);
    }

    /// <summary>
    /// Enable the checkboxes for all the tags in <c>tags</c>. Unrecognised tags are skipped.
    /// </summary>
    /// <param name="tags"></param>
    public void SetTags(HashSet<Tag> tags)
    {
        foreach (var tag in tags)
        {
            if (tagBoxes.TryGetValue(tag, out CheckBox value))
            {
                value.SetPressedNoSignal(true);
            } 
            else
            {
                GD.PrintErr($"Tag '{tag}' not found");
            }
        }
        EmitSignal(SignalName.TagsStateChanged);
    }

    private void OnAllPressed()
    {
        SetAll(true);
    }

    private void OnNonePressed()
    {
        SetAll(false);
    }

    private void SetAll(bool value)
    {
        foreach ((var k, _) in tagBoxes)
        {
            tagBoxes[k].ButtonPressed = value;
        }
        for (int i = 0; i < tagBoxes.Count; i++)
        {
            GetChild(i + checkboxStartIndex).GetNode<CheckBox>("CheckBox").SetPressedNoSignal(value);
        }
        EmitSignal(SignalName.TagsStateChanged);
    }

    private void CheckBoxToggled(bool toggledOn)
    {
        EmitSignal(SignalName.TagsStateChanged);
    }

    public HashSet<Tag> GetCheckedTags()
    {
        // For loop would probably be more efficient
        return [..tagBoxes.Where((kv) => kv.Value.ButtonPressed).Select(kv => kv.Key)];
    }
}
