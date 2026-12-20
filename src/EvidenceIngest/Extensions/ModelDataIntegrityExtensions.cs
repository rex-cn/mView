using System.Text.RegularExpressions;

namespace EvidenceIngest.Extensions;

public static partial class ModelDataIntegrityExtensions
{
    public static bool HasDataIntegrity(this RegisterRequest request, out string error)
    {
        if (string.IsNullOrWhiteSpace(request.RecordingId) ||
            string.IsNullOrWhiteSpace(request.SourceDeviceId) ||
            string.IsNullOrWhiteSpace(request.Sha256Hash) ||
            string.IsNullOrWhiteSpace(request.StorageUri))
        {
            error = "All recording fields are required.";
            return false;
        }

        if (!Sha256HashRegex().IsMatch(request.Sha256Hash.Trim()))
        {
            error = "Sha256Hash must contain exactly 64 lowercase hexadecimal characters.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static bool HasDataIntegrity(this RegisterDerivativeRequest request, out string error)
    {
        if (string.IsNullOrWhiteSpace(request.DerivativeId) ||
            string.IsNullOrWhiteSpace(request.Kind) ||
            string.IsNullOrWhiteSpace(request.Sha256Hash) ||
            string.IsNullOrWhiteSpace(request.StorageUri) ||
            string.IsNullOrWhiteSpace(request.SourceDeviceId))
        {
            error = "All derivative fields are required.";
            return false;
        }

        if (request.Kind is not ("transcript" or "playable-clip"))
        {
            error = "Kind must be transcript or playable-clip.";
            return false;
        }

        if (!Sha256HashRegex().IsMatch(request.Sha256Hash.Trim()))
        {
            error = "Sha256Hash must contain exactly 64 lowercase hexadecimal characters.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    [GeneratedRegex(@"\A[0-9a-f]{64}\z")]
    private static partial Regex Sha256HashRegex();
}
