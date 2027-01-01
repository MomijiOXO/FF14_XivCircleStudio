using System.Numerics;

namespace XivCircle;

internal static class ScreenRotation {
    internal static Vector3 FlipFacing(Vector3 degrees) {
        // Dragging can leave yaw outside the slider's [-180,180] range.
        float yaw = degrees.Y % 360f;
        degrees.Y = yaw > 0f ? yaw - 180f : yaw + 180f;
        return degrees;
    }
}
