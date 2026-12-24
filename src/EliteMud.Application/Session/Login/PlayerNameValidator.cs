namespace EliteMud.Application.Session.Login;

public sealed class PlayerNameValidator
{
    public bool IsValid(string name)
    {
        if (name.Length is < 3 or > 16)
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetter(character))
            {
                return false;
            }
        }

        return true;
    }
}
