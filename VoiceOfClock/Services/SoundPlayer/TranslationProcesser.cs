using I18NPortable;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace VoiceOfClock.Services.SoundPlayer;

public sealed class TranslationProcesser 
{
    private readonly II18N _localize;

    public TranslationProcesser()
    {            
        _localize = new I18N().Init(typeof(App).Assembly)
            .SetFallbackLocale("en-US")
            .SetNotFoundSymbol("🍣")
#if DEBUG
            .SetThrowWhenKeyNotFound(true)
#endif
            ;
    }

    public void SetLocale(string language)
    {
        _localize.Locale = language;
    }

    public string TranslateTimeOfDay(DateTime time, bool is24h)
    {
        
        TimeSpan timeOfDay = time.TimeOfDay;
        if (is24h)
        {
            return "TimeOfDayToSpeechText_Hour_Minute".Translate(timeOfDay.Hours, timeOfDay.Minutes);
        }
        else
        {                
            if (timeOfDay.Hours < 12)
            {                    
                return "TimeOfDayToSpeechText_AMPM_Hour_Minute".Translate("Clock_AM".Translate(), timeOfDay.Hours, timeOfDay.Minutes);
            }
            else
            {
                return "TimeOfDayToSpeechText_AMPM_Hour_Minute".Translate("Clock_PM".Translate(), timeOfDay.Hours - 12, timeOfDay.Minutes);
            }                
        }
    }

    public string TranslateTimeSpan(TimeSpan timeSpan)
    {
        bool hasHour = timeSpan.TotalHours >= 1;
        bool hasMinutes = timeSpan.Minutes >= 1;
        bool hasSeconds = timeSpan.Seconds >= 1;
        if (hasHour && hasMinutes && hasSeconds)
        {
            return _localize.Translate("Time_HoursAndMinutesAndSeconds", timeSpan.Seconds, timeSpan.Minutes, (long)timeSpan.TotalHours);
        }
        else if (hasHour && hasMinutes && !hasSeconds)
        {
            return _localize.Translate("Time_HoursAndMinutes", timeSpan.Minutes, (long)timeSpan.TotalHours);
        }
        else if (hasMinutes && hasSeconds && !hasHour)
        {
            return _localize.Translate("Time_MinutesAndSeconds", timeSpan.Seconds, timeSpan.Minutes);
        }
        else if (hasHour && hasSeconds && !hasMinutes)
        {
            return _localize.Translate("Time_HoursAndSeconds", timeSpan.Seconds, (long)timeSpan.TotalHours);
        }
        else if (hasHour && !hasMinutes && !hasSeconds)
        {
            return _localize.Translate("Time_Hours", (long)timeSpan.TotalHours);
        }
        else if (hasMinutes && !hasHour && !hasSeconds)
        {
            return _localize.Translate("Time_Minutes", timeSpan.Minutes);
        }
        else
        {
            return _localize.Translate("Time_Seconds", timeSpan.Seconds);
        }
    }

    public (string TimeText, string AMPMText) TranslateAMPM(DateTime dateTime)
    {
        var cultureInfo = CultureInfo.GetCultureInfo(_localize.Locale);
        return (dateTime.ToString("h:m"), dateTime.ToString("tt", cultureInfo.DateTimeFormat));
    }

    public string TranslateAMPMWithNormalFormat(DateTime dateTime)
    {
        var cultureInfo = CultureInfo.GetCultureInfo(_localize.Locale);
        return dateTime.ToString("t", cultureInfo.DateTimeFormat);
    }

    public string Translate(string key)
    {
        return _localize.Translate(key);
    }

    public string Translate(string key, params object[] args)
    {
        return _localize.Translate(key, args);
    }        
}
