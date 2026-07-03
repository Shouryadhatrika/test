using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

public class DashboardController : Controller
{
    [HttpGet]
    [Route("/")]
    [Route("/Dashboard")]
    public IActionResult Index() => View();
}

public class MapsController : Controller
{
    [HttpGet] public IActionResult LiveStatus()   => View();
    [HttpGet] public IActionResult LiveTracking() => View();
    [HttpGet] public IActionResult History()      => View();
}

public class ReportViewController : Controller
{
    [HttpGet] public IActionResult Speed()          => View();
    [HttpGet] public IActionResult Stoppage()       => View();
    [HttpGet] public IActionResult Idle()           => View();
    [HttpGet] public IActionResult Distance()       => View();
    [HttpGet] public IActionResult Geofence()       => View();
    [HttpGet] public IActionResult MovementDetail() => View();
    [HttpGet] public IActionResult Events()         => View();
    [HttpGet] public IActionResult Performance()    => View();
    [HttpGet] public IActionResult DaySummary()     => View();
    [HttpGet] public IActionResult MonthSummary()   => View();
}

public class QuickViewController : Controller
{
    [HttpGet]
    public IActionResult Index() => View();
}

public class AccountController : Controller
{
    [HttpGet]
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
[Microsoft.AspNetCore.Authorization.Authorize]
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