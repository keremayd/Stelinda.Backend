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

public class GetScoreByIdQueryHandler : IRequestHandler<GetScoreByIdRequest, GetScoreWithLivesByIdResponse>
{
    private readonly IStelindaGenericRepository<User> _genericRepository;
    private readonly StelindaContext _context;

    public GetScoreByIdQueryHandler(IStelindaGenericRepository<User> genericRepository)
    {
        _genericRepository = genericRepository;
        _context = genericRepository.GetDbContext();
    }
    
    public async Task<GetScoreWithLivesByIdResponse> Handle(GetScoreByIdRequest request, CancellationToken cancellationToken)
    {
        await UserScoreSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);

        var user = await _genericRepository.FirstAsync(u => u.Id == request.UserId,
            user => new User() { Id = user.Id, FirstName = user.FirstName, ProfilePhoto = user.ProfilePhoto, UserScore = user.UserScore});

        if (user is null)
        {
            throw new StelindaException(ErrorCode.NoDataInUsers.CreateMessage(request.UserId),
                ErrorCode.NoDataInUsers.GetDescription(request.UserId), HttpStatusCode.BadRequest);
        }

        var premiumAvatar = await PremiumAvatars.ActiveAsync(_context, user.Id, cancellationToken);

        return new GetScoreWithLivesByIdResponse()
        {
            UserId = user.Id,
            DisplayName = user.DisplayName,
            Score = user.UserScore.Score,
            Experience = user.UserScore.Experience,
            ProfilePhotoKey = AvatarCatalog.KeyFor(user.ProfilePhoto, premiumAvatar, user.Id),
            HasPremiumAvatar = premiumAvatar != null,
        };
    }
}