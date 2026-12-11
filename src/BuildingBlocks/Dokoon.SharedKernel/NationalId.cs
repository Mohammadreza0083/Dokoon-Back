// TDD skeleton (E5)
namespace Dokoon.SharedKernel;

public sealed record NationalId
{
    private NationalId() { }

    public string Value => throw new NotImplementedException();
    public string Masked => throw new NotImplementedException();

    public static Result<NationalId> Create(string raw) => throw new NotImplementedException();

    public override string ToString() => throw new NotImplementedException();
}
