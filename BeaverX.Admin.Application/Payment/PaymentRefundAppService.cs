using BeaverX.Admin.Application.Contracts.Payment;
using BeaverX.Admin.Application.Contracts.Payment.Dtos;
using BeaverX.Admin.Application.Contracts.Rbac.Dtos;
using BeaverX.Admin.Application.Rbac;
using BeaverX.Admin.Domain.Payment;
using BeaverX.Admin.MooSql;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using mooSQL.data;

namespace BeaverX.Admin.Application.Payment;

public class PaymentRefundAppService : IPaymentRefundAppService, IScopedDependency
{
    private readonly IRepository<PaymentRefund> _refundRepository;
    private readonly MooSqlSession _session;

    public PaymentRefundAppService(
        IRepository<PaymentRefund> refundRepository,
        MooSqlSession session)
    {
        _refundRepository = refundRepository;
        _session = session;
    }

    public Task<PagedResultDto<PaymentRefundDto>> GetListAsync(
      PaymentRefundQueryDto input,
      CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var orderNo = input.OrderNo?.Trim();
        var refundNo = input.RefundNo?.Trim();

        var page = _session.GetRepository<PaymentRefund>().GetPageList(input.PageSize, input.Page, (c, r) =>
        {
            if (!string.IsNullOrWhiteSpace(orderNo))
            {
                c.whereLike(() => r.OrderNo, orderNo);
            }

            if (!string.IsNullOrWhiteSpace(refundNo))
            {
                c.whereLike(() => r.RefundNo, refundNo);
            }

            if (input.Status.HasValue)
            {
                c.where(() => r.Status, input.Status.Value);
            }

            c.orderByDesc(() => r.CreationTime);
        });

        return Task.FromResult(new PagedResultDto<PaymentRefundDto>
        {
            Total = page.Total,
            Items = page.Items.Select(PaymentMapper.ToRefundDto).ToList(),
        });
    }

    public async Task<PaymentRefundDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await _refundRepository.FindAsync(x => x.Id == id, cancellationToken);
        if (entity == null)
        {
            throw new BusinessException($"退款单不存在: {id}");
        }

        return PaymentMapper.ToRefundDto(entity);
    }
}
