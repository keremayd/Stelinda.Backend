using System.Net;
using Common.Enums;
using Common.Exceptions;
using Common.Extensions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Postgres;
using Postgres.Abstractions;
using Postgres.Models;
using Service.DataTransferObjects.Requests;
using Service.DataTransferObjects.Responses;
using Service.Helpers;

namespace Service.Handlers.Commands;

/// <summary>
/// Profil resmini hazır avatarlardan biri yapar.
/// Ücretsiz avatar <c>profilephoto</c> kolonuna yazılır ve seçili premium
/// avatar kalkar. Premium avatar yalnız premium üyeye açık ve
/// <c>user_avatar</c>'a yazılır; <c>profilephoto</c>'ya dokunulmaz, premium
/// bitince oradaki seçim kendiliğinden geri gelir.
/// </summary>
public class SetAvatarCommandHandler : IRequestHandler<SetAvatarRequest, SetAvatarResponse>
{
    private readonly StelindaContext _context;

    public SetAvatarCommandHandler(IStelindaGenericRepository<User> repository)
    {
        _context = repository.GetDbContext();
    }

    public async Task<SetAvatarResponse> Handle(SetAvatarRequest request, CancellationToken cancellationToken)
    {
        var isPremiumAvatar = AvatarCatalog.IsPremium(request.Key);
        if (!isPremiumAvatar && !AvatarCatalog.IsFree(request.Key))
        {
            throw new StelindaException(
                ErrorCode.AvatarInvalid.CreateMessage(request.Key),
                ErrorCode.AvatarInvalid.GetDescription(request.Key),
                HttpStatusCode.BadRequest);
        }

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken)
            ?? throw new StelindaException(
                ErrorCode.NoDataInUsers.CreateMessage(request.UserId),
                ErrorCode.NoDataInUsers.GetDescription(request.UserId),
                HttpStatusCode.NotFound);

        if (isPremiumAvatar)
        {
            var premiumUntil = await PremiumStatus.PremiumUntilAsync(_context, user.Id, cancellationToken);
            if (!PremiumRules.IsPremium(premiumUntil, DateTime.UtcNow))
            {
                throw new StelindaException(
                    ErrorCode.AvatarPremiumRequired.CreateMessage(request.Key),
                    ErrorCode.AvatarPremiumRequired.GetDescription(request.Key),
                    HttpStatusCode.Forbidden);
            }

            await UserAvatarSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
            var row = await _context.UserAvatars
                .FirstOrDefaultAsync(a => a.UserId == user.Id, cancellationToken);
            if (row is null)
            {
                _context.UserAvatars.Add(new UserAvatar
                {
                    UserId = user.Id,
                    PremiumAvatar = request.Key,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
            else
            {
                row.PremiumAvatar = request.Key;
                row.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync(cancellationToken);

            return new SetAvatarResponse { Key = request.Key };
        }

        user.ProfilePhoto = request.Key;
        await _context.SaveChangesAsync(cancellationToken);
        await PremiumAvatars.ClearAsync(_context, user.Id, cancellationToken);

        return new SetAvatarResponse { Key = request.Key };
    }
}
