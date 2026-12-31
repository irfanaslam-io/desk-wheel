using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Wheel.Core.Editing;
using Wheel.Core.Files;

namespace Wheel.App;

internal sealed partial class EditorWindow
{
    private sealed record Preferences(Annotation Style, uint[] Recent, bool Pressure, bool PixelEraser);
    private string PreferencesPath => Path.Combine(_platform.DataFolder, "Editor", "preferences.json");

    private void LoadPreferences()
    {
        try
        {
            if (!File.Exists(PreferencesPath) || new FileInfo(PreferencesPath).Length > 100000)
                return;
            var prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PreferencesPath));
            if (prefs is null)
                return;
            EditorDocuments.Validate(new(1, "preferences", "AA==", new([prefs.Style], null)));
            _style = prefs.Style;
            _recent.AddRange((prefs.Recent ?? []).Take(8));
            _pressureEnabled = prefs.Pressure;
            _pixelEraser = prefs.PixelEraser;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Log.Write(ex);
        }
    }

    private void SavePreferences()
    {
        try
        {
            var style = _style with
            {
                Id = "style",
                GroupId = null,
                Points = null,
                Pressures = null,
                ImageData = null,
                Text = null
            };
            SafeFile.WriteAllText(PreferencesPath, JsonSerializer.Serialize(new Preferences(style, _recent.ToArray(), _pressureEnabled, _pixelEraser)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write(ex);
        }
    }
}
