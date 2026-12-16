static class Out
{
    public static void Step(string text) => Console.WriteLine($"==> {text}");

    public static void Detail(string text) => Console.WriteLine($"    {text}");

    public static void Warn(string text) => Console.WriteLine($"  ! {text}");
}
