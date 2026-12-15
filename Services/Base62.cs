namespace QuickRoute.Services;

public static class Base62
{
    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    public static string Encode(long id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var code = new System.Text.StringBuilder();
        while (id > 0)
        {
            code.Insert(0, Alphabet[(int)(id % Alphabet.Length)]);
            id /= Alphabet.Length;
        }
        return code.ToString();
    }
}
