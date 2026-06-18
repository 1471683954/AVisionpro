namespace AVisionPro.App.Models;

public enum ImageResultState
{
    None,
    Ok,
    Ng,
}

public static class ImageResultStateExtensions
{
    public static string Label(this ImageResultState state) => state switch
    {
        ImageResultState.Ok => "OK",
        ImageResultState.Ng => "NG",
        _ => string.Empty,
    };
}
