using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// Registered with services.AddHttpClient<WeatherClient>(...), so IHttpClientFactory manages the HttpClient lifetime.
public class WeatherClient
{
    private readonly HttpClient _http;

    public WeatherClient(HttpClient http) => _http = http;

    public Task<string> GetForecastAsync(string city, CancellationToken cancellationToken = default) =>
        _http.GetStringAsync($"forecast?city={Uri.EscapeDataString(city)}", cancellationToken);
}
