using System.ComponentModel.DataAnnotations;
namespace A1_EventSignup.Models;
public class AttendeeForm
{
    [Required, StringLength(100)]
    public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";
}
