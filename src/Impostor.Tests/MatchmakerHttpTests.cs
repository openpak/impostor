using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Impostor.Api.Innersloth;
using Impostor.Server.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Impostor.Tests
{
    public class MatchmakerHttpTests
    {
        [Fact]
        public void TokenControllerReturnsFutureUtcExpiry()
        {
            var controller = new TokenController();
            var before = DateTime.UtcNow;

            var result = controller.GetToken(new TokenController.TokenRequest
            {
                ProductUserId = "puid-123",
                Username = "Player",
                ClientVersion = 50666750,
                Language = Language.English,
            });

            var after = DateTime.UtcNow;

            var ok = Assert.IsType<OkObjectResult>(result);
            var encoded = Assert.IsType<string>(ok.Value);
            var rawJson = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));

            using (var doc = JsonDocument.Parse(rawJson))
            {
                var expiresAtRaw = doc.RootElement.GetProperty("Content").GetProperty("ExpiresAt").GetString();
                Assert.NotNull(expiresAtRaw);
                Assert.EndsWith("Z", expiresAtRaw, StringComparison.Ordinal);
            }

            var token = JsonSerializer.Deserialize<TokenController.Token>(rawJson);
            Assert.NotNull(token);
            Assert.Equal("puid-123", token.Content.ProductUserId);
            Assert.Equal(50666750, token.Content.ClientVersion);
            Assert.Equal(DateTimeKind.Utc, token.Content.ExpiresAt.Kind);
            Assert.InRange(token.Content.ExpiresAt, before.AddHours(24), after.AddHours(24));
        }

        [Fact]
        public void TokenPayloadDefaultExpiryIsFutureUtc()
        {
            var before = DateTime.UtcNow;
            var payload = new TokenController.TokenPayload
            {
                ProductUserId = "puid-456",
                ClientVersion = 50666750,
            };
            var after = DateTime.UtcNow;

            Assert.Equal(DateTimeKind.Utc, payload.ExpiresAt.Kind);
            Assert.InRange(payload.ExpiresAt, before.AddHours(24), after.AddHours(24));
        }

        [Fact]
        public void FiltersControllerGetFilterTagsReturnsEmptyArray()
        {
            var controller = new FiltersController();

            var withoutLang = Assert.IsType<OkObjectResult>(controller.GetFilterTags());
            Assert.Empty(Assert.IsType<string[]>(withoutLang.Value));

            var withLang = Assert.IsType<OkObjectResult>(controller.GetFilterTags("256"));
            Assert.Empty(Assert.IsType<string[]>(withLang.Value));
        }

        [Fact]
        public async Task HttpEndpointsServeValidTokenFiltersAndFilterTagsAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
            builder.Services.AddControllers().AddApplicationPart(typeof(TokenController).Assembly);

            var app = builder.Build();
            app.MapControllers();

            await app.StartAsync();
            try
            {
                var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
                var baseUrl = Assert.Single(addresses.Addresses);

                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };

                var before = DateTime.UtcNow;
                using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, "/api/user")
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new
                        {
                            Puid = "puid-switch",
                            Username = "SwitchPlayer",
                            ClientVersion = 50666750,
                            Language = 0,
                        }),
                        Encoding.UTF8,
                        "application/json"),
                };
                tokenRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

                using var tokenResponse = await client.SendAsync(tokenRequest);
                var after = DateTime.UtcNow;

                Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
                var encodedToken = await tokenResponse.Content.ReadAsStringAsync();
                var decodedToken = JsonSerializer.Deserialize<TokenController.Token>(Convert.FromBase64String(encodedToken));
                Assert.NotNull(decodedToken);
                Assert.Equal("puid-switch", decodedToken.Content.ProductUserId);
                Assert.Equal(50666750, decodedToken.Content.ClientVersion);
                Assert.Equal(DateTimeKind.Utc, decodedToken.Content.ExpiresAt.Kind);
                Assert.InRange(decodedToken.Content.ExpiresAt, before.AddHours(24), after.AddHours(24));

                using var filtersRequest = new HttpRequestMessage(HttpMethod.Get, "/api/filters");
                filtersRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", encodedToken);
                using var filtersResponse = await client.SendAsync(filtersRequest);
                Assert.Equal(HttpStatusCode.OK, filtersResponse.StatusCode);
                using (var filtersDoc = JsonDocument.Parse(await filtersResponse.Content.ReadAsStringAsync()))
                {
                    var filters = filtersDoc.RootElement.GetProperty("filters").EnumerateArray().Select(e => e.GetString()).ToArray();
                    Assert.Contains("Tags", filters);
                    Assert.Contains("NumImposters", filters);
                }

                using var filterTagsWithLang = new HttpRequestMessage(HttpMethod.Get, "/api/filtertags?lang=256");
                filterTagsWithLang.Headers.Authorization = new AuthenticationHeaderValue("Bearer", encodedToken);
                using var filterTagsWithLangResponse = await client.SendAsync(filterTagsWithLang);
                Assert.Equal(HttpStatusCode.OK, filterTagsWithLangResponse.StatusCode);
                Assert.Equal("[]", await filterTagsWithLangResponse.Content.ReadAsStringAsync());

                using var filterTagsNoLangResponse = await client.GetAsync("/api/filtertags");
                Assert.Equal(HttpStatusCode.OK, filterTagsNoLangResponse.StatusCode);
                Assert.Equal("[]", await filterTagsNoLangResponse.Content.ReadAsStringAsync());
            }
            finally
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }
    }
}
