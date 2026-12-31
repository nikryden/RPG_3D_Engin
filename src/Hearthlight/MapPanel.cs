using Axiom.Core.World;
using ImGuiNET;

/// <summary>What the panel of the editor shows while the map is open: the names on it.</summary>
internal static class MapPanel
{
    public static void Show(Editor editor, MapView view, float scale)
    {
        var (map, changes) = (editor.Game.Map, editor.Changes);
        ImGui.TextUnformatted("Names on the map");
        if (ImGui.BeginListBox("##names", new(-1, 130 * scale)))
        {
            foreach (var (id, one) in map.Names)
                if (ImGui.Selectable($"{one.Text}##{id}", view.Name == id)) view.Name = id;
            ImGui.EndListBox();
        }
        if (ImGui.Button("New name")) view.Name = changes.AddName(new("New name", MathF.Round(view.Area.Middle.X), MathF.Round(view.Area.Middle.Y)));
        if (view.Name is not { } chosen || !map.Names.TryGetValue(chosen, out var name))
        {
            ImGui.TextWrapped("Drag a name on the map to move it.");
            return;
        }
        ImGui.SameLine();
        if (ImGui.Button("Delete name")) { changes.SetName(chosen, null); view.Name = null; return; }

        // One time in the text field, or one drag of the slider, is one step for undo.
        void Track()
        {
            if (ImGui.IsItemActivated()) changes.Begin();
            if (ImGui.IsItemDeactivated()) changes.End();
        }
        string text = name.Text;
        if (ImGui.InputText("Name", ref text, 40) && text.Trim().Length > 0) changes.SetName(chosen, name = name with { Text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) });
        Track();
        int kind = (int)name.Kind;
        string[] kinds = Enum.GetNames<NameKind>();
        if (ImGui.Combo("Kind", ref kind, kinds, kinds.Length)) changes.SetName(chosen, name = name with { Kind = (NameKind)kind });
        float turn = name.Turn;
        if (ImGui.SliderFloat("Slant", ref turn, -90, 90, "%.0f deg", ImGuiSliderFlags.NoInput)) changes.SetName(chosen, name with { Turn = MathF.Round(turn) });
        Track();
    }
}
