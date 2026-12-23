namespace MarkdownSpy;

using System.IO;

internal sealed partial class MainForm
{
	private void LoadToolbarImages()
	{
		SetButtonImage(this.backButton, "Backwards");
		SetButtonImage(this.forwardButton, "Forwards");
		SetButtonImage(this.contentsButton, "HelpTableOfContents");
	}

	private void OnBackClick(object? sender, EventArgs e) => this.MoveHistory(-1);

	private void OnForwardClick(object? sender, EventArgs e) => this.MoveHistory(1);

	private void OnContentsButtonClick(object? sender, EventArgs e) => this.SetContentsVisible(this.contentsButton.Checked);

	private void OnContentsMenuClick(object? sender, EventArgs e) => this.SetContentsVisible(this.contentsMenu.Checked);

	private static void SetButtonImage(ToolStripButton button, string imageName)
	{
		string suffix = Application.SystemColorMode == SystemColorMode.Dark ? ".Dark" : string.Empty;
		using Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream($"MarkdownSpy.Images.{imageName}{suffix}.png")!;
		using Image image = Image.FromStream(stream);
		button.Image = new Bitmap(image);
		button.DisplayStyle = ToolStripItemDisplayStyle.Image;
	}

	private void SetContentsVisible(bool visible)
	{
		this.contentsMenu.Checked = visible;
		this.contentsButton.Checked = visible;
		this.UpdateViewerOptions();
		if (this.options.RememberContents)
		{
			this.SavePreference(ViewerOptions.ContentsSetting, visible);
		}

		this.FocusViewer();
	}
}
