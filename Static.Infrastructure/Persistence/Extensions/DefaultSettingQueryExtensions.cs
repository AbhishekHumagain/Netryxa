using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Static.Domain.Entities;

namespace Static.Infrastructure.Persistence.Extensions;

public static class DefaultSettingQueryExtensions
{
    public static async Task<T?> DeserializeDefaultSetting<T>(this IQueryable<DefaultSetting> defaultSetting,
        string staticSettings) where T : class
    {
        var value = await defaultSetting.FirstOrDefaultAsync(x => x.Name.ToLower() == staticSettings.ToLower());
        if (value is null) return null;
        return JsonConvert.DeserializeObject<T>(value?.Value!)!;
    }
    
}
