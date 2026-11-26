using System.Net.Http;
using System.Threading.Tasks;

public class WeatherClient
{
    // Called on every incoming web request.
    public async Task<string> GetForecastAsync(string city)
    {
        using (var client = new HttpClient())
        {
            return await client.GetStringAsync($"https://api.example.com/forecast?city={city}");
        }
    }
}
