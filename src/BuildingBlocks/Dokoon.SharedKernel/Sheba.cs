// TDD skeleton (E5)
namespace Dokoon.SharedKernel;

public sealed record Sheba
{
    private Sheba() { }

    public string Value => throw new NotImplementedException();
    public string Masked => throw new NotImplementedException();

    public static Result<Sheba> Create(string raw) => throw new NotImplementedException();

    public override string ToString() => throw new NotImplementedException();
}
