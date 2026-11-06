using ITPE3200.Core.Workflows;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ITPE3200.Api.Middleware;

public sealed class BusinessRuleExceptionHandler(
    ILogger<BusinessRuleExceptionHandler> logger,
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BusinessRuleException rule)
            return false;

        var statusCode = rule.Failure switch
        {
            RuleFailure.InvalidInput => StatusCodes.Status400BadRequest,
            RuleFailure.NotFound => StatusCodes.Status404NotFound,
            RuleFailure.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };

        logger.LogWarning("Request rejected by business rule {Code}: {Message}", rule.Code, rule.Message);
        httpContext.Response.StatusCode = statusCode;
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = rule.Message,
                Extensions = { ["code"] = rule.Code }
            }
        });
        return true;
    }
}
