using System.Buffers.Text;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Zinnur.Infrastructure.Options;
using Zinnur.Infrastructure.Services;

namespace Zinnur.IntegrationTests.Recordings;

/// <summary>
/// XONA BOSHQARUVI TOKENI (2026-12-01).
///
/// 🔴 Prod'da dars yakunlanganda LiveKit `DeleteRoom` ni "permissions denied"
/// (401) bilan rad etardi: token'da faqat `roomAdmin` bor edi, LiveKit esa
/// xonani o'chirish uchun `roomCreate` talab qiladi. Natijada tugagan dars
/// xonasi ochiq qolardi.
/// </summary>
public sealed class LiveKitRoomControlTokenTests
{
    private const string RoomName = "session-8223";

    [Fact]
    public async Task DeleteRoom_SignsWithRoomCreateGrant()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler);
        var client = Create(http);

        var result = await client.DeleteRoomAsync(RoomName);

        result.Succeeded.Should().BeTrue(result.Error);
        handler.Last!.Url.AbsolutePath.Should().Be("/twirp/livekit.RoomService/DeleteRoom");

        var video = Claims(handler.Last.Token).RootElement.GetProperty("video");
        video.GetProperty("roomCreate").GetBoolean().Should().BeTrue("DeleteRoom faqat roomCreate bilan ishlaydi");
        video.GetProperty("room").GetString().Should().Be(RoomName);
    }

    [Fact]
    public async Task RemoveParticipant_DoesNotCarryRoomCreate()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler);
        var client = Create(http);

        await client.RemoveParticipantAsync(RoomName, "42");

        var video = Claims(handler.Last!.Token).RootElement.GetProperty("video");
        video.GetProperty("roomAdmin").GetBoolean().Should().BeTrue();
        video.TryGetProperty("roomCreate", out _).Should().BeFalse("ortiqcha huquq berilmaydi");
    }

    private static LiveKitRoomControlClient Create(HttpClient http) =>
        new(
            new SingleClientFactory(http),
            new FixedOptions(new LiveKitOptions
            {
                Url = "ws://livekit:7880",
                ApiKey = "devkey",
                ApiSecret = "test-secret-at-least-32-characters-long",
            }),
            NullLogger<LiveKitRoomControlClient>.Instance);

    private static JsonDocument Claims(string token)
    {
        var parts = token.Split('.');
        parts.Should().HaveCount(3);
        return JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
    }

    private sealed record Captured(Uri Url, string Token);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public Captured? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = new Captured(request.RequestUri!, request.Headers.Authorization?.Parameter ?? string.Empty);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class FixedOptions(LiveKitOptions current) : IRuntimeOptions<LiveKitOptions>
    {
        public LiveKitOptions Current => current;
    }
}
