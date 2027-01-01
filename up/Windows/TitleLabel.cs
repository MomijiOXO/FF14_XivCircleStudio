using Dalamud.Bindings.ImGui;

namespace XivCircle;

internal sealed partial class VideoTitles {
    internal static void DrawLabel(string label){
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(label);
        ImGui.PopTextWrapPos();
    }
}
