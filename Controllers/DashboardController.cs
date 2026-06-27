using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

public class DashboardController : Controller
{
    [Route("/")]
    [Route("/Dashboard")]
    public IActionResult Index() => View();
}

public class MapsController : Controller
{
    public IActionResult LiveStatus()   => View();
    public IActionResult LiveTracking() => View();
    public IActionResult History()      => View();
}

public class ReportViewController : Controller
{
    public IActionResult Speed()          => View();
    public IActionResult Stoppage()       => View();
    public IActionResult Idle()           => View();
    public IActionResult Distance()       => View();
    public IActionResult Geofence()       => View();
    public IActionResult MovementDetail() => View();
    public IActionResult Events()         => View();
    public IActionResult Performance()    => View();
    public IActionResult DaySummary()     => View();
    public IActionResult MonthSummary()   => View();
}

public class QuickViewController : Controller
{
    public IActionResult Index() => View();
}

public class AccountController : Controller
{
    public IActionResult Login() => View();

    [HttpPost]
    public IActionResult Logout()
    {
        Response.Cookies.Delete("jwt");
        return Redirect("/Account/Login");
    }
}

[ApiController]
[Route("api/maps")]
public class MapsApiController : ControllerBase
{
    private readonly IConfiguration _config;
    public MapsApiController(IConfiguration config) => _config = config;

    [HttpGet("key")]
    public IActionResult GetKey()
    {
        var key = _config["GoogleMaps:ApiKey"];
        return Ok(new { key });
    }
}