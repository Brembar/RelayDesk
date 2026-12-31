using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RelayDesk;

public record Connection(string Kind, string BaseUrl, string Model, string Key, string Effort = "")
{
    [System.Text.Json.Serialization.JsonIgnore] public Action<System.Net.Http.Headers.HttpResponseHeaders>? Observe {get;init;}
    public override string ToString() => $"{Kind} / {Model}";
}

public record Turn(string Role, string Text, byte[]? Image = null);

public class HostOfflineException(string message):InvalidOperationException(message);
public static partial class Providers
{
    private static readonly HttpClient Local = Client(false);
    private static readonly HttpClient Cloud = Client(true);

    private static HttpClient Client(bool allowProxy) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = allowProxy,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(12),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private static bool IsLocal(Connection c) => c.Kind is "Local" or "Ollama";

    private static Uri Endpoint(Connection c, string path)
    {
        if (!Uri.TryCreate(c.BaseUrl.Trim().TrimEnd('/') + "/" + path, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0
            || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("Enter an API base URL without credentials, a query or a fragment.");

        if (IsLocal(c))
        {
            if (!uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                && !(IPAddress.TryParse(uri.Host, out var addr) && IPAddress.IsLoopback(addr)))
                throw new ArgumentException("Local profiles can only connect to localhost or a loopback IP address.");
        }
        else
        {
            var expected = c.Kind switch
            {
                "OpenAI" => "api.openai.com",
                "Anthropic" => "api.anthropic.com",
                "Gemini" => "generativelanguage.googleapis.com",
                "DeepSeek" => "api.deepseek.com",
                "Fireworks" => "api.fireworks.ai",
                "OpenRouter" => "openrouter.ai",
                "Custom" => null,
                _ => throw new ArgumentException("Choose a supported provider.")
            };
            if (uri.Scheme != "https")
                throw new ArgumentException("Cloud connections require an HTTPS endpoint.");
            if (expected != null && !uri.IdnHost.Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Use {expected} for {c.Kind} or choose Custom for a different gateway.");
            if (c.Kind == "OpenRouter" && (!uri.IsDefaultPort || uri.AbsolutePath != "/api/v1/" + path))
                throw new ArgumentException("Use https://openrouter.ai/api/v1 for OpenRouter.");
            if (expected != null && string.IsNullOrWhiteSpace(c.Key))
                throw new ArgumentException($"Enter an API key for {c.Kind}.");
        }
        return uri;
    }

    private static async Task<T> Request<T>(Connection c, string path, object? body, TimeSpan timeout,
        Func<HttpContent, CancellationToken, Task<T>> read, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        var token = deadline.Token;
        using var req = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, Endpoint(c, path));
        if (body != null) req.Content = JsonContent.Create(body);
        var key = c.Key.Trim();
        if (key.Any(ch => ch < 33 || ch > 126))
            throw new ArgumentException("The key contains whitespace or invalid characters. Paste the key alone.");
        if (c.Kind == "Anthropic")
        {
            req.Headers.Add("x-api-key", key);
            req.Headers.Add("anthropic-version", "2023-06-01");
        }
        else if (key.Length > 0)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            // Some local OpenAI-compatible servers require Content-Length.
            if (req.Content != null) await req.Content.LoadIntoBufferAsync(token).ConfigureAwait(false);
            using var response = await (IsLocal(c) ? Local : Cloud)
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if(req.Method==HttpMethod.Post)c.Observe?.Invoke(response.Headers);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                var hint = status switch
                {
                    >= 300 and < 400 => "Redirect blocked. Enter the final API base URL.",
                    401 or 403 => "Check your API key and model access.",
                    402 => "Check your API credit or billing setup.",
                    404 => "Check the API base URL and model ID. If model listing is unavailable, enter the model ID manually.",
                    413 => "The request is too large. Reduce the chat history or image size.",
                    429 => "Rate or quota limit reached. Check your usage before retrying.",
                    >= 500 => "The provider is unavailable or the model failed to load.",
                    _ => "Check the model ID, context length and support for chat, streaming and any attached images."
                };
                // Remote error text can echo API secrets or message content.
                throw new InvalidOperationException($"{c.Kind} returned HTTP {status}. {hint}");
            }
            return await read(response.Content, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"{c.Kind} timed out. Check the endpoint and the loaded model.");
        }
        catch (HttpRequestException)
        {
            throw new HostOfflineException(IsLocal(c)
                ? "Could not connect to the local API. Start the server and check its port and base URL."
                : $"Could not connect to {c.Kind}. Check the endpoint, network and TLS settings.");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Unexpected API response. Check the provider type and base URL.");
        }
    }

    private static JsonElement Field(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    private static string StringField(JsonElement e, string name)
        => Field(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : "";

    public static Task<List<string>> ModelsAsync(Connection c, CancellationToken ct)
        => IsCli(c.Kind) ? CliModelsAsync(c.Kind, ct) :
        c.Kind=="Grok" ? GrokApi.ModelsAsync(c,ct) :
        c.Kind=="ChatGPT" ? ChatGptAuth.ModelsAsync(c,ct) :
        Request(c, c.Kind == "OpenRouter" ? "models/user" : "models", null, TimeSpan.FromSeconds(20), async (content, token) =>
        {
            using var doc = await content.ReadFromJsonAsync<JsonDocument>(token).ConfigureAwait(false);
            var items = Field(doc?.RootElement ?? default, "data");
            if (items.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Model discovery is unavailable. Enter a model ID manually.");
            return items.EnumerateArray().Select(x => StringField(x, "id"))
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        }, ct);

    private static object FormatTurn(Turn turn, bool anthropic)
    {
        if (turn.Role is not ("user" or "assistant"))
            throw new ArgumentException("Use user or assistant as the message role.");
        if (turn.Image is not { Length: > 0 })
            return new { role = turn.Role, content = turn.Text };
        if (turn.Role != "user") throw new ArgumentException("Attach screenshots to user messages only.");

        var data = Convert.ToBase64String(turn.Image);
        var parts = new List<object>();
        if (turn.Text.Length > 0) parts.Add(new { type = "text", text = turn.Text });
        if (anthropic)
            parts.Add(new { type = "image", source = new { type = "base64", media_type = "image/png", data } });
        else
            parts.Add(new { type = "image_url", image_url = new { url = "data:image/png;base64," + data } });
        return new { role = turn.Role, content = parts };
    }

    public static Task<string> ChatAsync(Connection c, string system, List<Turn> messages,
        Action<string> onDelta, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (IsCli(c.Kind)) return CliReply(c, system, messages, onDelta, ct);
        if (c.Kind=="Grok") return GrokApi.ChatAsync(c,system,messages,onDelta,ct);
        if (c.Kind=="ChatGPT") return ChatGptAuth.ChatAsync(c,system,messages,onDelta,ct);
        if (string.IsNullOrWhiteSpace(c.Model)) throw new ArgumentException("Choose or enter a model ID.");
        var native = c.Kind == "Anthropic";
        var turns = messages.Select(m => FormatTurn(m, native)).ToList();
        if (!native && system.Length > 0)
            turns.Insert(0, new { role = "system", content = system });
        var model = c.Model.Trim();
        object body = native
            ? new { model, messages = turns, system, stream = true, max_tokens = 4096 }
            : new { model, messages = turns, stream = true };
        return Request(c, native ? "messages" : "chat/completions", body, TimeSpan.FromMinutes(15),
            (content, token) => ReadReply(content, onDelta, token), ct);
    }

    private static async Task<string> ReadReply(HttpContent content, Action<string> onDelta, CancellationToken token)
    {
        var output = new StringBuilder();
        bool complete = false;
        void Add(string text)
        {
            if (text.Length == 0) return;
            output.Append(text);
            onDelta(text);
        }
        void Consume(JsonElement e)
        {
            if (Field(e, "error").ValueKind == JsonValueKind.Object || StringField(e, "type") == "error")
                throw new InvalidOperationException("The provider interrupted generation. Check the model, input size and quota.");

            var choices = Field(e, "choices");
            if (choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
            {
                var choice = choices[0];
                var part = Field(choice, "delta");
                if (part.ValueKind != JsonValueKind.Object) part = Field(choice, "message");
                Add(StringField(part, "content"));
                Add(StringField(part, "refusal"));
                var finish = StringField(choice, "finish_reason");
                if (finish == "length") throw new InvalidOperationException("Model output limit reached. Ask for a shorter response.");
                complete |= finish.Length > 0;
            }
            switch (StringField(e, "type"))
            {
                case "message":
                    var blocks = Field(e, "content");
                    if (blocks.ValueKind == JsonValueKind.Array)
                        foreach (var b in blocks.EnumerateArray())
                            if (StringField(b, "type") == "text") Add(StringField(b, "text"));
                    break;
                case "content_block_delta":
                    var delta = Field(e, "delta");
                    if (StringField(delta, "type") == "text_delta") Add(StringField(delta, "text"));
                    break;
                case "message_delta":
                    if (StringField(Field(e, "delta"), "stop_reason") == "max_tokens")
                        throw new InvalidOperationException("Model output limit reached. Ask for a shorter response.");
                    break;
                case "message_stop":
                    complete = true;
                    break;
            }
        }

        // Accept a regular JSON response when the backend ignores stream=true.
        if (content.Headers.ContentType?.MediaType?.Equals("application/json", StringComparison.OrdinalIgnoreCase) == true)
        {
            using var doc = await content.ReadFromJsonAsync<JsonDocument>(token).ConfigureAwait(false);
            Consume(doc?.RootElement ?? default);
            complete = true;
        }
        else
        {
            using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line)
            {
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                var chunk = line[5..].Trim();
                if (chunk == "[DONE]") { complete = true; break; }
                if (chunk.Length == 0) continue;
                using var doc = JsonDocument.Parse(chunk);
                Consume(doc.RootElement);
            }
        }
        if (!complete) throw new InvalidOperationException("The response stream ended before the provider finished.");
        if (output.Length == 0) throw new InvalidOperationException("No text returned. Check that this model supports chat.");
        return output.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Pointer; }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob data, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob result);
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob data, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob result);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static string Seal(string key) => Transform(key, true);
    public static string Unseal(string cipher) => Transform(cipher, false);

    private static string Transform(string input, bool protect)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var bytes = protect ? Encoding.UTF8.GetBytes(input) : Convert.FromBase64String(input);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        Blob source = new() { Size = bytes.Length, Pointer = pin.AddrOfPinnedObject() };
        Blob result = default;
        try
        {
            const int ForbidUi = 1; // Windows DPAPI current-user scope.
            bool ok = protect
                ? CryptProtectData(ref source, 0, 0, 0, 0, ForbidUi, out result)
                : CryptUnprotectData(ref source, 0, 0, 0, 0, ForbidUi, out result);
            if (!ok) throw new CryptographicException(protect
                ? "Windows could not protect this API key."
                : "Windows could not open this saved key. Re-enter it in your current Windows profile.");
            var buffer = new byte[result.Size];
            Marshal.Copy(result.Pointer, buffer, 0, result.Size);
            try { return protect ? Convert.ToBase64String(buffer) : Encoding.UTF8.GetString(buffer); }
            finally
            {
                CryptographicOperations.ZeroMemory(buffer);
                if (!protect) Marshal.Copy(buffer, 0, result.Pointer, buffer.Length);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            pin.Free();
            if (result.Pointer != IntPtr.Zero) LocalFree(result.Pointer);
        }
    }
}
