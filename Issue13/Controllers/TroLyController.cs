using Microsoft.AspNetCore.Mvc;
using MoneyCare.Data;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Services;
namespace MoneyCare.Controllers;
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class TroLyController(MoneyCareContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => HttpContext.Session.GetInt32("UserId") is int uid && await db.NguoiDung.AnyAsync(x=>x.UserId==uid,ct) ? View() : RedirectToAction("Login","Account");
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(string? question, CancellationToken ct)
    {
        if(HttpContext.Session.GetInt32("UserId") is not int uid || !await db.NguoiDung.AnyAsync(x=>x.UserId==uid,ct)) return RedirectToAction("Login","Account");
        ViewBag.Question=question;
        ViewBag.Answer=string.IsNullOrWhiteSpace(question)||question.Length>500 ? "Nhập câu hỏi từ 1 đến 500 ký tự." : await new TroLyTaiChinhService(db).Answer(uid,question,ct);
        return View();
    }
}
