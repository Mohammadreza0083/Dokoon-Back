using Dokoon.BuildingBlocks.Application;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Media.Application.UploadImage;

/// <param name="OwnerId">The signed-in caller (claim "sub").</param>
/// <param name="Content">The raw file; read at most up to the size limit + 1 byte.</param>
/// <param name="DeclaredLength">The length the client declared; checked first, never trusted alone.</param>
/// <remarks>Not transactional: decoding and the S3 PUT run with no pooled connection held; the one row is saved last.</remarks>
/// <param name="Purpose">Optional upload purpose supplied by the client.</param>
public sealed record UploadImageCommand(Guid OwnerId, Stream Content, long DeclaredLength, string? Purpose = null) : ICommand<Result<UploadedImage>>, INonTransactionalCommand;

public sealed record UploadedImage(string Id, string Url);
