using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Media.Application.UploadImage;

/// <summary>size ← sniff ← re-encode ← store ← record ← signed URL. Nothing is stored for a refused file.</summary>
#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class UploadImageCommandHandler(
    IImageProcessor images, IObjectStorage storage, IUploadRepository uploads, TimeProvider clock)
    : ICommandHandler<UploadImageCommand, Result<UploadedImage>>
{
    public ValueTask<Result<UploadedImage>> Handle(UploadImageCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
