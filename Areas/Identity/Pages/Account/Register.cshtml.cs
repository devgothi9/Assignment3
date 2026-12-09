// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel.DataAnnotations;
using System.Data;
using A1_EventSignup.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace A1_EventSignup.Areas.Identity.Pages.Account;

[AllowAnonymous]
public class RegisterModel(
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn,
    ApplicationDbContext db,
    IConfiguration configuration) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ReturnUrl { get; private set; }

    public class InputModel
    {
        [Required, EmailAddress]
        public string Email { get; set; } = "";

        [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
        public string Password { get; set; } = "";

        [Required, DataType(DataType.Password), Display(Name = "Confirm password"), Compare(nameof(Password))]
        public string ConfirmPassword { get; set; } = "";
    }

    public void OnGet(string? returnUrl = null) => ReturnUrl = returnUrl;

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid)
            return Page();

        var email = Input.Email.Trim();
        if (string.Equals(email, configuration["Lab6Demo:OrganizerEmail"], StringComparison.OrdinalIgnoreCase) ||
            string.Equals(email, configuration["Lab6Demo:AttendeeEmail"], StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(Input) + "." + nameof(Input.Email), "This email is reserved for a demo account.");
            return Page();
        }

        var (user, result) = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var newUser = new IdentityUser { UserName = email, Email = email };
            var registration = await users.CreateAsync(newUser, Input.Password);
            if (registration.Succeeded)
                registration = await users.AddToRoleAsync(newUser, EventRoles.Attendee);

            if (registration.Succeeded)
                await transaction.CommitAsync();

            return (newUser, registration);
        });

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return Page();
        }

        // Sign in after the account and its Attendee role are saved together.
        await signIn.SignInAsync(user, isPersistent: false);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Content("~/"));
    }
}
