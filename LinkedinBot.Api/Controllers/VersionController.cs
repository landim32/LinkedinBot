using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

[Route("api/version")]
[Tags("Version")]
[AllowAnonymous]
public class VersionController : LinkedinBotControllerBase
{
    [HttpGet(Name = "GetVersion")]
    public IActionResult Get() => Ok(new
    {
        Name = "LinkedinBot.Api",
        Version = typeof(Program).Assembly.GetName().Version?.ToString()
    });
}
