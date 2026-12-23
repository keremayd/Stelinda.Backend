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

namespace Service.Handlers.Queries;

/// <summary>
/// Gösterilen profil resmi (premium avatar dahil) ve seçim penceresinin
/// ihtiyacı olan durum. Giriş yanıtı da resmi buradan alır.
/// </summary>
public class GetAvatarStateQueryHandler : IRequestHandler<GetAvatarStateRequest, AvatarStateResponse>
{
    private readonly StelindaContext _context;

    public GetAvatarStateQueryHandler(IStelindaGenericRepository<User> repository)
    {
        _context = repository.GetDbContext();
    }

    public async Task<AvatarStateResponse> Handle(GetAvatarStateRequest request, CancellationToken cancellationToken)
    {
        var profilePhoto = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == request.UserId)
            .Select(u => new { u.ProfilePhoto })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new StelindaException(
                ErrorCode.NoDataInUsers.CreateMessage(request.UserId),
                ErrorCode.NoDataInUsers.GetDescription(request.UserId),
                HttpStatusCode.NotFound);

        var premiumUntil = await PremiumStatus.PremiumUntilAsync(_context, request.UserId, cancellationToken);
        var premiumAvatar = await PremiumAvatars.ActiveAsync(_context, request.UserId, cancellationToken);

        return new AvatarStateResponse
        {
            CurrentKey = AvatarCatalog.KeyFor(profilePhoto.ProfilePhoto, premiumAvatar, request.UserId),
            IsPremiumUser = PremiumRules.IsPremium(premiumUntil, DateTime.UtcNow),
        };
    }
}
