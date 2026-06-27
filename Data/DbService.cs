using Dapper;
using Npgsql;

namespace GpsTracking.Data;

public class DbService
{
    private readonly string _conn;
    
    public DbService(IConfiguration config)
    {
        _conn = config.GetConnectionString("Postgres")!;
        
        // Tell Dapper to map snake_case columns to PascalCase properties
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    public NpgsqlConnection Open() => new NpgsqlConnection(_conn);
}