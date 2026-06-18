namespace AVisionPro.App.Views;

public sealed class PixelProbeEventArgs : EventArgs
{
    public static new PixelProbeEventArgs Empty { get; } = new();

    public PixelProbeEventArgs(int x, int y, int gray)
    {
        HasValue = true;
        X = x;
        Y = y;
        Gray = gray;
    }

    private PixelProbeEventArgs()
    {
    }

    public bool HasValue { get; }
    public int X { get; }
    public int Y { get; }
    public int Gray { get; }
}
