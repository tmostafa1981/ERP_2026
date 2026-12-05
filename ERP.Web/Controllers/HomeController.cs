using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ERP.Web.Models;

namespace ERP.Web.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly IHostEnvironment _env;

    public HomeController(ILogger<HomeController> logger, IHostEnvironment env)
    {
        _logger = logger;
        _env = env;
    }

    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        var exceptionFeature = HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
        var ex = exceptionFeature?.Error;
        var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        if (ex != null)
        {
            _logger.LogError(ex, "Unhandled exception at {Path} (RequestId: {RequestId})", exceptionFeature?.Path, requestId);
        }

        if (_env.IsDevelopment())
        {
            ViewBag.ErrorMessage = ex?.Message;
            ViewBag.ErrorDetails = ex?.ToString();
            ViewBag.FailedPath = exceptionFeature?.Path;
        }
        else
        {
            ViewBag.ErrorMessage = "حدث خطأ غير متوقع في النظام. يرجى المحاولة لاحقاً أو التواصل مع الدعم الفني برقم الطلب.";
            ViewBag.ErrorDetails = null;
            ViewBag.FailedPath = null;
        }

        return View(new ErrorViewModel { RequestId = requestId });
    }
}
