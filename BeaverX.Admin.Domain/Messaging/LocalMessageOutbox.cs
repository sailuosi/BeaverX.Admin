using BeaverX.Domain.Entities;
using mooSQL.data;

namespace BeaverX.Admin.Domain.Messaging;

/// <summary>
/// CAP 娑堟伅娑堣垂璁板綍锛氬悓涓€ cap_message_id 鍙垚鍔熸秷璐逛竴娆★紝涓氬姟骞傜瓑鐢变笟鍔¤嚜琛屽鐞嗐€?
/// </summary>
[SooTable("local_message_outbox")]
public class LocalMessageOutbox : Entity
{
    public string CapMessageId { get; set; } = null!;

    public DateTime ConsumedTime { get; set; }
}
