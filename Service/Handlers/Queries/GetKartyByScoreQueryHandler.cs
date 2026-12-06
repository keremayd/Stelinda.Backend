using System.Net;
using Common.Enums;
using Common.Exceptions;
using Common.Extensions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Postgres;
using Postgres.Abstractions;
using Service.DataTransferObjects.Requests.Karty;
using Service.DataTransferObjects.Responses.Karty;
using Service.Helpers;
using KartyModel = Postgres.Models.Karty;

namespace Service.Handlers.Queries;

public class GetKartyByScoreQueryHandler : IRequestHandler<GetKartyByScoreRequest, GetKartyByScoreResponse>
{
    private readonly StelindaContext _context;

    public GetKartyByScoreQueryHandler(IStelindaGenericRepository<KartyModel> kartyRepository, IStelindaGenericRepository<Postgres.Models.UserKartyHistory> ukhRepository)
    {
        _context = kartyRepository.GetDbContext();
    }

    public async Task<GetKartyByScoreResponse> Handle(GetKartyByScoreRequest request, CancellationToken cancellationToken)
    {
        await KartyLearningSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);
        await KartyAudioSchemaHelper.EnsureCreatedAsync(_context, cancellationToken);

        // Kart puan bandından rastgele seçilmiyor: vadesi gelmiş tekrar (oyunun
        // payı kadar, yeni kelimelerle karışık), oyunun destesinden yeni
        // kelime, sonra pratik. Sıra `KartyScheduler`'da.
        var game = request.UnitSequence is int unit
            ? new KartyGameKey(
                unit,
                request.Deck is int deck && deck > 0 && !request.Reinforce ? deck : null,
                Math.Max(0, request.Reviews ?? 0),
                request.Reinforce)
            : null;
        var pick = await KartyScheduler.SelectAsync(
            _context, request.UserId, DateTime.UtcNow, game, cancellationToken);
        var selectedKartyId = pick.KartyId;

        var karty = selectedKartyId is null
            ? null
            : await _context.Karty
                .Where(q => q.KartyId == selectedKartyId)
                .Select(q => new
                {
                    q.KartyId,
                    q.NounText,
                    q.Article,
                    q.KartyUrl,
                    q.AudioUrl,
                    q.MinScore,
                    q.MaxScore,
                    Meaning = _context.KartyTranslations
                        .Where(row => row.KartyId == q.KartyId && row.Locale == request.Locale)
                        .Select(row => row.Meaning)
                        .FirstOrDefault(),
                })
                .FirstOrDefaultAsync(cancellationToken);

        if (karty is null)
        {
            throw new StelindaException(ErrorCode.NoDataFoundInKarty.CreateMessage(request.UserId),
                ErrorCode.NoDataFoundInKarty.GetDescription(request.UserId), HttpStatusCode.BadRequest);
        }

        // Kart seçildi; **nasıl sunulacağı** ayrı bir karar ve kullanıcının o
        // kelimeyle geçmişine bakıyor.
        var learning = await _context.UserKartyLearnings
            .FirstOrDefaultAsync(
                item => item.UserId == request.UserId && item.KartyId == karty.KartyId,
                cancellationToken);

        // Günün tekrarında soru tipi kartın oyundaki sırasından gelir; kutuya
        // göre hep artikel soruluyordu (`KartyPresentationPolicy.ForReviewTurn`).
        int? reviewTurn = pick.Stage == "review" && game is { IsReviewGame: true }
            ? game.ReviewsServed
            : null;
        var mode = KartyPresentationPolicy.Decide(
            learning, !string.IsNullOrEmpty(karty.AudioUrl), reviewTurn);

        var response = new GetKartyByScoreResponse
        {
            KartyId = karty.KartyId,
            Stage = pick.Stage,
            CorrectText = karty.NounText,
            Article = karty.Article,
            KartyUrl = karty.KartyUrl,
            AudioUrl = karty.AudioUrl,
            Meaning = karty.Meaning,
            MinScore = karty.MinScore,
            MaxScore = karty.MaxScore,
        };

        response.Mode = await KartyQuestionOptions.FillAsync(
            _context, request.UserId, response, mode, cancellationToken);
        return response;
    }
}
