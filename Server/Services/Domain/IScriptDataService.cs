using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Services.Domain;

public interface IScriptDataService
{
    Task<Result> AddOrUpdateSavedScript(SavedScript script, string userId);
    Task AddOrUpdateScriptSchedule(ScriptSchedule schedule);
    Task<Result<ScriptResult>> AddScriptResult(ScriptResultDto dto);
    Task<Result> AddScriptResultToScriptRun(string scriptResultId, int scriptRunId);
    Task AddScriptRun(ScriptRun scriptRun);
    Task DeleteSavedScript(Guid scriptId);
    Task DeleteScriptSchedule(int scriptScheduleId);
    ScriptResult[] GetAllCommandResults(string orgId);
    ScriptResult[] GetAllCommandResultsForUser(string orgId, string userName, string deviceId);
    ScriptResult[] GetAllScriptResults(string orgId, string deviceId);
    ScriptResult[] GetAllScriptResultsForUser(string orgId, string userName);
    Task<IEnumerable<ScriptRun>> GetPendingScriptRuns(string deviceId);
    Task<List<SavedScript>> GetQuickScripts(string userId);
    Task<Result<SavedScript>> GetSavedScript(Guid scriptId);
    Task<Result<SavedScript>> GetSavedScript(string userId, Guid scriptId);
    Task<List<SavedScript>> GetSavedScriptsWithoutContent(string userId, string organizationId);
    Task<Result<ScriptResult>> GetScriptResult(string resultId);
    Task<Result<ScriptResult>> GetScriptResult(string resultId, string orgId);
    Task<List<ScriptSchedule>> GetScriptSchedules(string organizationId);
    Task<List<ScriptSchedule>> GetScriptSchedulesDue();
}
