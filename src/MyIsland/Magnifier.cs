namespace MyIsland;

/// <summary>Tính độ phóng to của từng icon theo vị trí chuột.</summary>
public static class Magnifier
{
    /// <param name="centers">Tâm các icon khi chưa phóng to.</param>
    /// <param name="pointer">Vị trí chuột trên cùng thước đo; null khi chuột ở ngoài.</param>
    /// <param name="reach">Khoảng cách mà từ đó icon không còn bị ảnh hưởng.</param>
    public static double Scale(double center, double? pointer, double reach, double max)
    {
        if (pointer is not { } x) return 1;
        double distance = Math.Abs(x - center) / reach;
        return distance >= 1 ? 1 : 1 + (max - 1) * (Math.Cos(Math.PI * distance) + 1) / 2;
    }
}
