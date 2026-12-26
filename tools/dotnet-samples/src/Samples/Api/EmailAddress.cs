namespace Samples.Api;

public sealed record EmailAddress
{
    private readonly string _value;

    public EmailAddress(string value) => _value = value;

    public string Reveal() => _value;

    public override string ToString() => "[email]";
}
