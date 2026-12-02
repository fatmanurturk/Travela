using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Travela.Api.DriverDuty;

public class DriverDutyConcurrencyFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is DbUpdateConcurrencyException || context.Exception is SqlException { Number: 1205 } ||
            context.Exception is DbUpdateException { InnerException: SqlException { Number: 1205 } }) {
            context.Result = new ConflictObjectResult(new { code = "duty_concurrent_change", message = "Eşzamanlı veri değişikliği var. Güncel bilgileri yükleyip tekrar deneyin." });
            context.ExceptionHandled = true;
        }
    }
}
