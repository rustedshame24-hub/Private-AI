using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PrivateAI.Sources.Attendance;

namespace PrivateAI.Infrastructure.HrApi;

/// <summary>
/// How every HR API client asks the HR system: a GET whose failures become <see cref="AttendanceSourceException"/>
/// with a message that is safe to show and says what to check. Nothing that identifies an employee goes in a message.
/// </summary>
internal static class HrApiHttp
{
    /// <summary>The JSON body of GET <paramref name="pathAndQuery"/>.</summary>
    /// <exception cref="AttendanceSourceException">The HR API did not answer, answered with an error, or with something unreadable.</exception>
    public static async Task<T> GetAsync<T>(HttpClient httpClient, string pathAndQuery, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync(new Uri(pathAndQuery, UriKind.Relative), cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new AttendanceSourceException(
                AttendanceSourceError.Unavailable,
                $"The HR API is not reachable at {httpClient.BaseAddress}. Is it running, and is HrApi:BaseUrl right?",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled, but not by the caller: HttpClient.Timeout expired.
            throw new AttendanceSourceException(
                AttendanceSourceError.Unavailable, $"The HR API did not answer within {httpClient.Timeout}.", exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new AttendanceSourceException(
                    AttendanceSourceError.Failed, "The HR API refused the API key. Is HrApi:ApiKey the key of the HR system?");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new AttendanceSourceException(
                    AttendanceSourceError.Failed, $"The HR API returned HTTP {(int)response.StatusCode}.");
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                    ?? throw new AttendanceSourceException(AttendanceSourceError.Failed, "The HR API answered with an empty body.");
            }
            catch (JsonException exception)
            {
                throw new AttendanceSourceException(
                    AttendanceSourceError.Failed, "The HR API answered with something that is not valid JSON.", exception);
            }
        }
    }

    /// <summary>The path with the given parameters, escaped; those without a value are left out.</summary>
    public static string Query(string path, params (string Name, string? Value)[] parameters)
    {
        var given = parameters.Where(parameter => parameter.Value is not null)
            .Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value!)}")
            .ToList();
        return given.Count == 0 ? path : $"{path}?{string.Join('&', given)}";
    }
}
