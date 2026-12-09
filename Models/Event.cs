using System.ComponentModel.DataAnnotations;
namespace A1_EventSignup.Models;
public class Event
{
    public int Id { get; set; }
    [Required, StringLength(150)]
    public string Title { get; set; } = "";
    [Required, StringLength(4000)]
    public string Description { get; set; } = "";
    public DateTime Date { get; set; }
    [Required, StringLength(200)]
    public string Location { get; set; } = "";
    [StringLength(2048)]
    public string BannerUrl { get; set; } = "";
    public string? OrganizerUserId { get; set; }
    public List<Attendee> Attendees { get; set; } = [];
}
