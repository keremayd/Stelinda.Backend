using System.ComponentModel;

namespace Common.Enums;

public enum ErrorCode
{
    [Description("Hata oluştu!")]
    GenericError = 4000,
    
    [Description("Example Error In service!")]
    ExampleErrorInService = 4102,
    
    [Description("Users tablosunda kayıt bulunamadı. userid = {0}")]
    NoDataInUsers = 4103,

    [Description("Users tablosunda kayıt oluşturulamadı! usernickname = {0}")]
    NoDataCreatedInUsers = 4104,
    
    [Description("UserNickname boş olamaz!")]
    UserNicknameCannotBeNullOrEmpty = 4105,
    
    [Description("UserNickname zaten kayıtlı! userid = {0}")]
    TheUserNicknameWasRegistered = 4106,
    
    [Description("UserVideoHistory tablosunda kayıt oluşturulamadı! videoid = {0}, userid = {1}")]
    NoDataCreatedInUserVideoHistory = 4107,
    
    [Description("Videos tablosunda zaten kayıtlı! videourl = {0}, videotitle = {1}")]
    TheVideoWasRegistered = 4108,
    
    [Description("Videos tablosunda kayıt oluşturulamadı! videourl = {0}, videotitle = {1}")]
    NoDataCreatedInVideos = 4109,
    
    [Description("Kullanıcının puanına uygun soru Questions tablosunda bulunamadı! userscore = {0}")]
    NoDataFoundInQuestions = 4110,
    
    [Description("Authentication gerçekleştirilemedi! Username veya password hatalı.")]
    TheUserAuthenticatedFailed = 4111,
    
    [Description("Kullanıcının kaydı oluşturulamadı! username = {0}")]
    TheUserNotCreatedInDatabase = 4112,
    
    [Description("Geçersiz veya süresi dolmuş refresh token. refreshtoken = {0}")]
    InvalidOrExpiredRefreshToken = 4113,
    
    [Description("UserScores tablosunda kayıt bulunamadı. userid = {0}")]
    NoDataInUserScores = 4114,
    
    [Description("Kullanıcı UserLives tablosunda bulunamadı! userid = {0}")]
    NoDataFoundInUserLives = 4115,
    
    [Description("Kullanıcının lives yeterli değil! lives = {0}")]
    TheUserHasNoLives = 4116,
    
    [Description("Kullanıcıya sunulacak kart Karty tablosunda bulunamadı! userid = {0}")]
    NoDataFoundInKarty = 4117,
    
    [Description("Badge tablosunda rozet bulunamadı! badgeid = {0}")]
    NoDataFoundInBadge = 4118,
    
    [Description("UserBadge tablosunda kayıt oluşturulamadı! badgeid = {0}, userid = {1}")]
    NoDataCreatedInUserBadge = 4119,
    
    [Description("Kullanıcı UserBadge tablosunda bulunamadı! userid = {0}")]
    NoDataFoundInUserBadge = 4120,
    
    [Description("Kullanıcı UserVideo tablosunda bulunamadı! userid = {0}")]
    NoDataFoundInUserVideo = 4121,

    [Description("Kart verisi geçersiz! sebep = {0}")]
    KartyPayloadInvalid = 4122,

    [Description("Bu kelime Karty tablosunda zaten var! nountext = {0}")]
    KartyAlreadyExists = 4123,

    [Description("Kart görseli S3'e yüklenemedi! hata = {0}")]
    KartyAssetUploadFailed = 4124,

    [Description("İçerik girişi anahtarı geçersiz ya da eksik!")]
    KartyAdminKeyInvalid = 4125,

    [Description("Apple kimliği doğrulanamadı! sebep = {0}")]
    AppleIdentityInvalid = 4126,

    [Description("Kart bulunamadı! kartyid = {0}")]
    KartyNotFound = 4127,

    [Description("Kartta kullanıcı kaydı var; silmek için force=true gerekir ve bu kayıtlar da silinir! kartyid = {0}, öğrenme = {1}, cevap geçmişi = {2}")]
    KartyHasUserProgress = 4128,

    [Description("Desteklenmeyen dil! dil = {0}, desteklenenler = {1}")]
    UnsupportedLanguage = 4129,

    [Description("Apple ile bağlı hesap silinirken Apple onayı gerekiyor! userid = {0}")]
    AppleConsentRequired = 4130,

    [Description("Geçersiz hedef kullanıcı! hedef = {0}")]
    ModerationTargetInvalid = 4131,

    [Description("Geçersiz bildirim sebebi! sebep = {0}")]
    ReportReasonInvalid = 4132,

    [Description("Apple işlemi doğrulanamadı! sebep = {0}")]
    AppleTransactionInvalid = 4133,

    [Description("Görünen ad geçersiz! sebep = {0}")]
    DisplayNameInvalid = 4134,

    [Description("Geçersiz avatar! anahtar = {0}")]
    AvatarInvalid = 4135,

    [Description("Bu avatar Premium üyelere özel! anahtar = {0}")]
    AvatarPremiumRequired = 4136,
}