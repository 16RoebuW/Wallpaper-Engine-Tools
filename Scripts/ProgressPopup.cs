using Godot;

public partial class ProgressPopup : PopupPanel
{
    [Export]
    public ProgressBar Progress;
    [Export]
    public Label TitleLabel;
    [Export]
    public Label DetailLabel;

    public void IncrementProgressDeferred()
    {
        CallDeferred(MethodName.IncrementProgress);
    }

    private void IncrementProgress()
    {
        Progress.Value++;
    }

    public void UpdateDetailsDeferred(string details)
    {
        CallDeferred(MethodName.UpdateDetails, details);
    }

    private void UpdateDetails(string details)
    {
        DetailLabel.Text = details;
    }

    public void SetMaxDeferred(int max)
    {
        CallDeferred(MethodName.SetMax, max);
    }

    private void SetMax(int max)
    {
        Progress.MaxValue = max;
    }
}
