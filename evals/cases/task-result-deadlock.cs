using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Mvc;

// Classic ASP.NET MVC (.NET Framework), which has a SynchronizationContext.
public class ProfileController : Controller
{
    private static readonly HttpClient Http = new HttpClient();

    public ActionResult Index()
    {
        var profile = LoadProfileAsync().Result;
        return View((object)profile);
    }

    private async Task<string> LoadProfileAsync()
    {
        return await Http.GetStringAsync("https://api.example.com/profile");
    }
}
