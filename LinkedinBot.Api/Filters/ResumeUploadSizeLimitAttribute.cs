using LinkedinBot.DTO.Models;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Api.Filters;

/// <summary>
/// Request body limit taken from ResumeUpload:MaxSizeBytes (plus room for the multipart envelope).
/// A resource filter runs before model binding reads the body; [RequestSizeLimit] only takes constants.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class ResumeUploadSizeLimitAttribute : Attribute, IResourceFilter
{
    private const long MultipartOverheadBytes = 64 * 1024;

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var settings = context.HttpContext.RequestServices.GetRequiredService<IOptions<ResumeUploadSettings>>().Value;
        var feature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = settings.MaxSizeBytes + MultipartOverheadBytes;
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
