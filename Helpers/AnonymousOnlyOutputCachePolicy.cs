using Microsoft.AspNetCore.OutputCaching;

namespace TellaStore.Helpers;

/// <summary>
/// سياسة Output Cache صريحة: لا نخزّن ولا نقدّم من الكاش أي طلب لمستخدم مسجّل دخول.
/// الـ _Layout بيعرض اسم المستخدم والأفاتار وزر الإشعارات وفورم تسجيل الخروج،
/// فلو صفحة مستخدم اتخزنت هتتقدّم لأي زائر تاني (تسريب بيانات).
/// ملحوظة: الـ default policy في ASP.NET بتعمل نفس الفحص، بس بتعتمد على إن
/// UseAuthentication يشتغل قبل UseOutputCache؛ الفحص هنا بيضمن السلوك حتى لو الترتيب اتغيّر.
/// </summary>
public sealed class AnonymousOnlyOutputCachePolicy : IOutputCachePolicy
{
    public static readonly AnonymousOnlyOutputCachePolicy Instance = new();

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        var isAuthenticated = http.User?.Identity?.IsAuthenticated == true
            || !string.IsNullOrEmpty(http.Request.Headers.Authorization);

        if (isAuthenticated)
        {
            context.AllowCacheLookup = false;
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellationToken)
        => ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellationToken)
    {
        // لو الرد بيحط كوكي (مثلاً antiforgery لأول زيارة) ما ينفعش يتخزن ويتقدّم لزائر تاني
        if (!Microsoft.Extensions.Primitives.StringValues.IsNullOrEmpty(
                context.HttpContext.Response.Headers.SetCookie))
        {
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }
}
