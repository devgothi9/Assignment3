using System.ComponentModel.DataAnnotations;
namespace A1_EventSignup.Models;
// Bind only editable fields. Never bind IDs, attendees, or stored banner URLs.
public class EventForm
{
    [Required, StringLength(150)]
    public string Title { get; set; } = "";
    [Required, StringLength(4000)]
    public string Description { get; set; } = "";
    [Required, Display(Name = "Date and time")]
    public DateTime? Date { get; set; }
    [Required, StringLength(200)]
    public string Location { get; set; } = "";
    [Display(Name = "Banner image")]
    public IFormFile? Banner { get; set; }
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public string CurrentBannerUrl { get; set; } = "";
}
