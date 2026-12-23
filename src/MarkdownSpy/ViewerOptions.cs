namespace MarkdownSpy;

using Menees;

internal sealed record ViewerOptions(bool ReloadPrevious, bool RememberContents, string PreferredEditor, bool UseNotepadPlusPlus, bool UseVsCode)
{
	internal const string ContentsSetting = "Table of Contents";

	internal static ViewerOptions Default { get; } = new(false, true, string.Empty, true, true);

	internal static ViewerOptions Load(ISettingsNode settings) => new(
		settings.GetValue("Reload Previous Document", Default.ReloadPrevious),
		settings.GetValue("Remember Table of Contents", Default.RememberContents),
		settings.GetValue("Preferred Editor", Default.PreferredEditor),
		settings.GetValue("Use Notepad++", Default.UseNotepadPlusPlus),
		settings.GetValue("Use VS Code", Default.UseVsCode));

	internal void Save(ISettingsNode settings)
	{
		settings.SetValue("Reload Previous Document", this.ReloadPrevious);
		settings.SetValue("Remember Table of Contents", this.RememberContents);
		settings.SetValue("Preferred Editor", this.PreferredEditor);
		settings.SetValue("Use Notepad++", this.UseNotepadPlusPlus);
		settings.SetValue("Use VS Code", this.UseVsCode);
	}
}
