using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WorkoutAgentic.Api.Data;

namespace WorkoutAgentic.Api.Features.Auth;

// Operator-only console commands. No public endpoint or shared admin password.
internal static class AccessAdministration
{
    public static async Task<bool> TryRunAsync(IServiceProvider services, IConfiguration configuration)
    {
        var command = configuration["AccessAdmin:Command"];
        if (command is null) return false;
        try
        {
            using var scope = services.CreateScope();
            var result = await ExecuteAsync(scope.ServiceProvider, configuration, command);
            Console.WriteLine(result);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            Console.Error.WriteLine(exception.Message);
            Environment.ExitCode = 1;
        }
        return true;
    }

    internal static async Task<string> ExecuteAsync(IServiceProvider services, IConfiguration configuration, string command)
    {
        var email = configuration["AccessAdmin:Email"]?.Trim() ?? "";
        if (email.Length > 180 || !new EmailAddressAttribute().IsValid(email))
            throw new ArgumentException("Indicá AccessAdmin:Email con un correo válido.");
        if (command is not ("invite" or "renew" or "suspend"))
            throw new ArgumentException("AccessAdmin:Command debe ser invite, renew o suspend.");
        var days = configuration.GetValue<int>("AccessAdmin:Days");
        if (command != "suspend" && days is < 1 or > 366)
            throw new ArgumentException("Indicá AccessAdmin:Days entre 1 y 366.");
        var hours = configuration.GetValue("AccessAdmin:InvitationHours", 72);
        Uri? origin = null;
        if (command == "invite" && (hours is < 1 or > 168
            || !Uri.TryCreate(configuration["Auth:PublicOrigin"], UriKind.Absolute, out origin)
            || origin.Scheme != "https" || origin.UserInfo.Length != 0))
            throw new ArgumentException("Configurá Auth:PublicOrigin con HTTPS e InvitationHours entre 1 y 168.");

        var db = services.GetRequiredService<CapturasDbContext>();
        await db.Database.MigrateAsync();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email);
        if (command == "invite")
        {
            if (user is not null) throw new InvalidOperationException("La cuenta ya existe. Usá renew para habilitarla.");
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var normalized = users.NormalizeEmail(email)!;
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Reissuing an invitation revokes earlier links for that email.
            await db.StudentInvitations.Where(i => i.NormalizedEmail == normalized && i.ConsumedUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.ExpiresUtc, DateTime.UtcNow));
            db.StudentInvitations.Add(new StudentInvitation
            {
                TokenHash = StudentInvitation.Hash(token), NormalizedEmail = normalized,
                ExpiresUtc = DateTime.UtcNow.AddHours(hours), AccessDays = days,
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            // Deliberate console output for the operator; never written to application logs.
            return $"{origin!.GetLeftPart(UriPartial.Authority)}/registro#email={Uri.EscapeDataString(email)}&invitation={token}";
        }
        if (user is null) throw new InvalidOperationException("No existe una cuenta con ese correo.");
        await using var update = await db.Database.BeginTransactionAsync();
        var student = await db.Alumnos.SingleAsync(a => a.Id == user.StudentId);
        student.Estado = command == "suspend" ? "INACTIVO" : "ACTIVO";
        user.AccessExpiresUtc = command == "suspend" ? DateTime.UtcNow : DateTime.UtcNow.AddDays(days);
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) throw new InvalidOperationException("No se pudo actualizar el acceso.");
        await db.SaveChangesAsync();
        await update.CommitAsync();
        return command == "suspend" ? "Acceso suspendido y sesiones revocadas." : "Acceso habilitado por el plazo indicado; sesiones anteriores revocadas.";
    }
}
