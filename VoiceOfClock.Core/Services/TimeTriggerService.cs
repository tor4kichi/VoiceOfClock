using CommunityToolkit.Mvvm.Messaging;
using LiteDB;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VoiceOfClock.Core.Contracts.Models;
using VoiceOfClock.Core.Contracts.Services;
using static VoiceOfClock.Core.Contracts.Services.ITimeTriggerServiceBase<System.Guid>;

namespace VoiceOfClock.Core.Services;


public sealed class TimeTriggerEntity
{
    [BsonId]
    public Guid Id { get; set; } = Guid.Empty;

    public DateTime TriggerTime { get; set; }

    public DateTime? PreparationTime { get; set; }

    public bool IsPrepared { get; set; }

    [BsonIgnore]
    public DateTime NextTriggerTime => PreparationTime is { } preparationTime && !IsPrepared
        ? preparationTime
        : TriggerTime;

    public string? GroupId { get; set; }
}


public sealed class TimeTriggerRepository : Core.Infrastructure.LiteDBRepositoryBase<TimeTriggerEntity>
{
    public TimeTriggerRepository(ILiteDatabase database)
         : base(database)
    {
        _collection.EnsureIndex(x => x.TriggerTime);
        _collection.EnsureIndex(x => x.GroupId);
    }

    public TimeTriggerEntity? GetNextTrigger()
    {
        return _collection.FindAll().OrderBy(x => x.NextTriggerTime).FirstOrDefault();
    }
}


public sealed class TimeTriggerService 
    : ITimeTriggerService
    , IDisposable
    , IApplicationLifeCycleAware
{
    private readonly ISingleTimeTrigger _timeTrigger;
    private readonly TimeTriggerRepository _timeTriggerRepository;

    public event EventHandler<TimeTriggeredEventArgs>? TimeTriggered;
    public event EventHandler<TimeTriggeredEventArgs>? TimePreparing;


    public TimeTriggerService(
        ISingleTimeTrigger timeTrigger
        , TimeTriggerRepository timeTriggerRepository
        )
    {
        _timeTrigger = timeTrigger;
        _timeTriggerRepository = timeTriggerRepository;
        _timeTrigger.TimeArrived += OnTimeArrived;        
    }

    public void Dispose()
    {
        _timeTrigger.TimeArrived -= OnTimeArrived;
    }

    private void OnTimeArrived(object? sender, ISingleTimeTrigger.TimeTriggerRecievedEventArgs e)
    {
        var entity = _timeTriggerRepository.FindById(e.argument);
        if (entity == null)
        {
            throw new InvalidOperationException();
        }

        if (e.TriggerTime != entity.NextTriggerTime)
        {
            return;
        }

        if (entity.PreparationTime.HasValue && !entity.IsPrepared && DateTime.Now < entity.TriggerTime)
        {
            entity.IsPrepared = true;
            _timeTriggerRepository.UpdateItem(entity);
            UpdateNextTrigger();
            TimePreparing?.Invoke(this, new TimeTriggeredEventArgs()
            {
                Id = entity.Id,
                TriggerTime = entity.TriggerTime,
                GroupId = entity.GroupId,
            });
            return;
        }

        _timeTriggerRepository.DeleteItem(entity.Id);

        UpdateNextTrigger();

        TimeTriggered?.Invoke(this, new TimeTriggeredEventArgs()
        {
            Id = entity.Id,
            TriggerTime = entity.TriggerTime,
            GroupId = entity.GroupId,
        });
    }


    void IApplicationLifeCycleAware.Initialize()
    {
        UpdateNextTrigger();
    }

    void IApplicationLifeCycleAware.Suspending()
    {
        
    }

    void IApplicationLifeCycleAware.Resuming()
    {
        
    }


    public void SetTimeTrigger(Guid id, DateTime triggerTime, string? groud_id = null, TimeSpan? preparationLeadTime = null)
    {
        if (preparationLeadTime is { } leadTime && leadTime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(preparationLeadTime), "Preparation lead time must be positive.");
        }

        if (_timeTriggerRepository.Exists(x => x.Id == id))
        {
            _timeTriggerRepository.DeleteItem(id);
        }

        _timeTriggerRepository.CreateItem(new TimeTriggerEntity
        {
            Id = id,
            TriggerTime = triggerTime,
            PreparationTime = preparationLeadTime.HasValue ? triggerTime - preparationLeadTime.Value : null,
            GroupId = groud_id,
        });

        UpdateNextTrigger();
    }

    public void SetTimeTriggerGroup(string? groud_id, IEnumerable<(Guid id, DateTime triggerTime)> triggers)
    {
        foreach (var trigger in triggers)
        {
            if (_timeTriggerRepository.Exists(x => x.Id == trigger.id))
            {
                _timeTriggerRepository.DeleteItem(trigger.id);
            }

            _timeTriggerRepository.CreateItem(new TimeTriggerEntity { Id = trigger.id, TriggerTime = trigger.triggerTime, GroupId = groud_id });
        }

        UpdateNextTrigger();
    }

    private void UpdateNextTrigger()
    {
        var nextTrigger = _timeTriggerRepository.GetNextTrigger();
        if (nextTrigger != null)
        {
            _timeTrigger.SetTimeTrigger(nextTrigger.NextTriggerTime, nextTrigger.Id);
        }
        else
        {
            _timeTrigger.Clear();
        }
    }

    public void ClearTimeTriggerGroup(string groupId)
    {
        _timeTriggerRepository.DeleteMany(x => x.GroupId == groupId);

        UpdateNextTrigger();
    }

    public void ClearTimeTriggerGroup(Guid id)
    {
        if (_timeTriggerRepository.Exists(x => x.Id == id))
        {
            _timeTriggerRepository.DeleteItem(id);
        }

        UpdateNextTrigger();
    }

    public void DeleteTimeTrigger(Guid id, string? groud_id = null)
    {
        if (groud_id == null)
        {
            _timeTriggerRepository.DeleteItem(id);
        }
        else
        {
            _timeTriggerRepository.DeleteMany(x => x.GroupId == groud_id && x.Id == id);
        }

        UpdateNextTrigger();
    }

    public DateTime? GetTimeTrigger(Guid id)
    {
        var timer = _timeTriggerRepository.FindById(id);
        if (timer == null) { return default(DateTime?); }

        return timer.TriggerTime;
    }
}
