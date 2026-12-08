namespace Isdlc.Domain.Meetings;

/// <summary>
/// The kind of meeting: Genel, Müşteri, İç, Durum. RemoveFormSpecificFields mapped the earlier eight types onto these.
/// </summary>
public enum MeetingType
{
    General,
    Customer,
    Internal,
    Status,
}
