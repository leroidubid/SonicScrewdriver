namespace SonicScrewdriver.Settings;

/// <summary>A quiet-hours window: from Start to End every day ("HH:mm", it may cross midnight), the master volume stays at or under CapPercent.</summary>
public sealed record QuietWindow(string Start, string End, int CapPercent);
