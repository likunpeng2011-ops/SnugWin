namespace SnugWin.Core;

public readonly record struct PointD(double X, double Y)
{
    public static readonly PointD Zero = new(0, 0);

    public double DistanceTo(PointD other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

public readonly record struct SizeD(double Width, double Height)
{
    public static readonly SizeD Zero = new(0, 0);
}

public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public static readonly RectD Zero = new(0, 0, 0, 0);

    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public SizeD Size => new(Width, Height);

    public bool Contains(PointD p) =>
        p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
}
