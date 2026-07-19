using System.Text.Json;
using BeaverX.Admin.Application.Contracts.Exports;
using BeaverX.Admin.Domain.Dict;
using BeaverX.Admin.Domain.Shared.Exports;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using MiniExcelLibs;

namespace BeaverX.Admin.Application.Exports.Handlers;

public class DictDataExportHandler : IExportHandler, IScopedDependency
{
    private const int MaxRows = 100_000;

    private readonly IRepository<DictData> _dictDataRepository;
    private readonly IRepository<DictType> _dictTypeRepository;

    public DictDataExportHandler(
        IRepository<DictData> dictDataRepository,
        IRepository<DictType> dictTypeRepository)
    {
        _dictDataRepository = dictDataRepository;
        _dictTypeRepository = dictTypeRepository;
    }

    public string ExportType => ExportTypes.SystemDictData;

    public string DisplayName => "字典数据";

    public async Task<ExportHandlerResult> ExportAsync(
        string? parametersJson,
        CancellationToken cancellationToken = default)
    {
        long? dictTypeId = null;
        string? typeCode = null;
        string? keyword = null;

        if (!string.IsNullOrWhiteSpace(parametersJson))
        {
            var parameters = JsonSerializer.Deserialize<DictDataExportParameters>(
                parametersJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (parameters?.DictTypeId is > 0)
            {
                dictTypeId = parameters.DictTypeId.Value;
            }

            typeCode = parameters?.TypeCode?.Trim();
            keyword = parameters?.Keyword?.Trim();
        }

        if (!dictTypeId.HasValue && !string.IsNullOrWhiteSpace(typeCode))
        {
            var dictType = await _dictTypeRepository.FindAsync(x => x.Code == typeCode, cancellationToken);
            dictTypeId = dictType?.Id;
            if (!dictTypeId.HasValue)
            {
                return await EmptyResultAsync(cancellationToken);
            }
        }

        var items = await _dictDataRepository.GetListAsync(
            x =>
                (!dictTypeId.HasValue || x.DictTypeId == dictTypeId.Value) &&
                (string.IsNullOrWhiteSpace(keyword) ||
                 x.Label.Contains(keyword) ||
                 x.Value.Contains(keyword)),
            cancellationToken);

        var typeIds = items.Select(x => x.DictTypeId).Distinct().ToList();
        var types = typeIds.Count == 0
            ? []
            : await _dictTypeRepository.GetListAsync(x => typeIds.Contains(x.Id), cancellationToken);
        var typeMap = types.ToDictionary(x => x.Id);

        var rows = items
            .OrderBy(x => typeMap.GetValueOrDefault(x.DictTypeId)?.Code)
            .ThenBy(x => x.Sort)
            .Take(MaxRows)
            .Select(x =>
            {
                var dictType = typeMap.GetValueOrDefault(x.DictTypeId);
                return new
                {
                    字典类型 = dictType?.Name ?? string.Empty,
                    类型编码 = dictType?.Code ?? string.Empty,
                    标签 = x.Label,
                    值 = x.Value,
                    排序 = x.Sort,
                    状态 = x.IsEnabled ? "启用" : "禁用",
                    备注 = x.Remark ?? string.Empty
                };
            })
            .ToList();

        var stream = new MemoryStream();
        await stream.SaveAsAsync(rows, cancellationToken: cancellationToken);
        stream.Position = 0;

        return new ExportHandlerResult
        {
            Content = stream,
            FileName = $"{DisplayName}_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
        };
    }

    private static async Task<ExportHandlerResult> EmptyResultAsync(CancellationToken cancellationToken)
    {
        var stream = new MemoryStream();
        await stream.SaveAsAsync(Array.Empty<object>(), cancellationToken: cancellationToken);
        stream.Position = 0;

        return new ExportHandlerResult
        {
            Content = stream,
            FileName = $"字典数据_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
        };
    }

    private sealed class DictDataExportParameters
    {
        public long? DictTypeId { get; set; }
        public string? TypeCode { get; set; }
        public string? Keyword { get; set; }
    }
}
