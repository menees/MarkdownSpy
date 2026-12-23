namespace MarkdownSpy;

using System.IO;
using System.Xml;

internal static class ExportImage
{
	private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
	private static readonly byte[] JpegSignature = [255, 216, 255];
	private static readonly byte[] IconSignature = [0, 0, 1, 0];

	internal static async Task<string?> TryEmbedAsync(string source, CancellationToken cancellationToken)
	{
		string? result = null;
		if (GetLocalPath(source) is { } path)
		{
			try
			{
				byte[] data = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
				if (GetMediaType(data, path) is { } mediaType)
				{
					result = $"data:{mediaType};base64,{Convert.ToBase64String(data)}";
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or XmlException)
			{
				// Keep the source link if the image is unavailable or unsupported.
			}
		}

		return result;
	}

	private static string? GetLocalPath(string source)
	{
		string? path = null;
		if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && uri.IsFile)
		{
			string localPath = uri.LocalPath;
			string? root = Path.GetPathRoot(localPath);
			if (!string.IsNullOrEmpty(root) && Path.IsPathFullyQualified(localPath) && !localPath.AsSpan(root.Length).Contains(':')
				&& !localPath.StartsWith(@"\\.\", StringComparison.Ordinal) && !localPath.StartsWith(@"\\?\", StringComparison.Ordinal))
			{
				path = localPath;
			}
		}

		return path;
	}

	private static string? GetMediaType(byte[] data, string path)
	{
		const int AvifTypeOffset = 4;
		const int RiffTypeOffset = 8;
		const int ContainerHeaderSize = 12;
		string? mediaType = null;
		ReadOnlySpan<byte> bytes = data;
		if (bytes.StartsWith(PngSignature))
		{
			mediaType = "image/png";
		}
		else if (bytes.StartsWith(JpegSignature))
		{
			mediaType = "image/jpeg";
		}
		else if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))
		{
			mediaType = "image/gif";
		}
		else if (bytes.Length >= ContainerHeaderSize && bytes.StartsWith("RIFF"u8)
			&& bytes[RiffTypeOffset..ContainerHeaderSize].SequenceEqual("WEBP"u8))
		{
			mediaType = "image/webp";
		}
		else if (bytes.Length >= ContainerHeaderSize && (bytes[AvifTypeOffset..ContainerHeaderSize].SequenceEqual("ftypavif"u8)
			|| bytes[AvifTypeOffset..ContainerHeaderSize].SequenceEqual("ftypavis"u8)))
		{
			mediaType = "image/avif";
		}
		else if (bytes.StartsWith("BM"u8))
		{
			mediaType = "image/bmp";
		}
		else if (bytes.StartsWith(IconSignature))
		{
			mediaType = "image/x-icon";
		}
		else if (Path.GetExtension(path).Equals(".svg", StringComparison.OrdinalIgnoreCase))
		{
			using MemoryStream stream = new(data);
			using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
			mediaType = reader.MoveToContent() == XmlNodeType.Element && reader.LocalName == "svg"
				&& reader.NamespaceURI == "http://www.w3.org/2000/svg" ? "image/svg+xml" : null;
		}

		return mediaType;
	}
}
