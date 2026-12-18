using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace WealthPortal.Infrastructure.Persistence;

public static class DbErrors
{
    /// <summary>2601 = unique index, 2627 = unique or primary key constraint.</summary>
    public static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 };
}
