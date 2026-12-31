namespace BugStencil.Domain.Reports;

/// <summary>Where a report's re-encoded image is stored. There is no public URL and no original file name.</summary>
public sealed class Screenshot
{
    public const int ObjectKeyMaxLength = 180;
    public const int ContentTypeMaxLength = 20;

    private Screenshot()
    {
    }

    public long ReportId { get; private set; }

    public string ObjectKey { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public int ByteCount { get; private set; }

    public static Screenshot Create(string objectKey, string contentType, int byteCount) =>
        new() { ObjectKey = objectKey, ContentType = contentType, ByteCount = byteCount };
}
