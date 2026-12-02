using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Media.Application.UploadImage;

/// <param name="OwnerId">The signed-in caller (claim "sub").</param>
/// <param name="Content">The raw file; read at most up to the size limit + 1 byte.</param>
/// <param name="DeclaredLength">The length the client declared; checked first, never trusted alone.</param>
public sealed record UploadImageCommand(Guid OwnerId, Stream Content, long DeclaredLength) : ICommand<Result<UploadedImage>>;

public sealed record UploadedImage(string Id, string Url);
