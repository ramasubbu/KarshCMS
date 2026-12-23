using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class BillTemplateRepository : IBillTemplateRepository
{
    private readonly IDbConnectionFactory _db;

    public BillTemplateRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<BillTemplate>> GetAllAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<BillTemplate>("SELECT * FROM bill_templates ORDER BY IsDefault DESC, Name");
    }

    public async Task<BillTemplate?> GetByIdAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<BillTemplate>(
            "SELECT * FROM bill_templates WHERE Id = @Id", new { Id = id });
    }

    public async Task<BillTemplate?> GetDefaultAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<BillTemplate>(
            "SELECT * FROM bill_templates WHERE IsDefault = 1 LIMIT 1");
    }

    public async Task<int> CreateAsync(BillTemplate template)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            @"INSERT INTO bill_templates (Name, HeaderText, SubHeaderText, AddressText, PhoneText, GSTNumber, FooterText, TermsText, ShowLogo, PaperWidth, IsDefault)
              VALUES (@Name, @HeaderText, @SubHeaderText, @AddressText, @PhoneText, @GSTNumber, @FooterText, @TermsText, @ShowLogo, @PaperWidth, @IsDefault);
              SELECT LAST_INSERT_ID();",
            template);
    }

    public async Task UpdateAsync(BillTemplate template)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            @"UPDATE bill_templates SET
                Name = @Name, HeaderText = @HeaderText, SubHeaderText = @SubHeaderText,
                AddressText = @AddressText, PhoneText = @PhoneText, GSTNumber = @GSTNumber,
                FooterText = @FooterText, TermsText = @TermsText, ShowLogo = @ShowLogo,
                PaperWidth = @PaperWidth, IsDefault = @IsDefault, UpdatedAt = NOW()
              WHERE Id = @Id",
            template);
    }

    public async Task SetDefaultAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync("UPDATE bill_templates SET IsDefault = 0");
        await conn.ExecuteAsync("UPDATE bill_templates SET IsDefault = 1 WHERE Id = @Id", new { Id = id });
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync("DELETE FROM bill_templates WHERE Id = @Id AND IsDefault = 0", new { Id = id });
    }
}
