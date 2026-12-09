using System.ComponentModel.DataAnnotations;
namespace A1_EventSignup.Models;
public class Attendee
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    [Required, StringLength(100)]
    public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";
    public int EventId { get; set; }
    public string? UserId { get; set; }
}
