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
/// Görünen adın değişmesi (profildeki kalem). Eski kayıtlardaki soyad da
/// burada silinir: ad değişince artık hiçbir yerde gerekmiyor. @kullanıcı adı
/// değişmez.
/// </summary>
public class UpdateDisplayNameCommandHandler
    : IRequestHandler<UpdateDisplayNameRequest, UpdateDisplayNameResponse>
{
    private readonly StelindaContext _context;

    public UpdateDisplayNameCommandHandler(IStelindaGenericRepository<User> repository)
    {
        _context = repository.GetDbContext();
    }

    public async Task<UpdateDisplayNameResponse> Handle(
        UpdateDisplayNameRequest request,
        CancellationToken cancellationToken)
    {
        var name = DisplayNameRules.Require(request.DisplayName);

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken)
            ?? throw new StelindaException(
                ErrorCode.NoDataInUsers.CreateMessage(request.UserId),
                ErrorCode.NoDataInUsers.GetDescription(request.UserId),
                HttpStatusCode.NotFound);

        user.FirstName = name;
        user.LastName = string.Empty;
        await _context.SaveChangesAsync(cancellationToken);

        return new UpdateDisplayNameResponse { DisplayName = name };
    }
}
