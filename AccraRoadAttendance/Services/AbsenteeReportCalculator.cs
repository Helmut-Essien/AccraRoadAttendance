using AccraRoadAttendance.Models;

namespace AccraRoadAttendance.Services
{
    public sealed record AbsenteeServiceInstance(DateTime ServiceDate, ServiceType ServiceType);

    public sealed record AbsenteeMemberInfo(
        string Id,
        string FullName,
        DateTime MembershipStartDate,
        bool IsActive);

    public sealed record AbsenteeAttendanceFact(
        string MemberId,
        DateTime ServiceDate,
        ServiceType ServiceType,
        AttendanceStatus Status);

    public sealed record AbsenteeReportRow(
        string FullName,
        int Present,
        int Excused,
        int EligibleServices,
        double AttendancePercentage);

    /// <summary>
    /// Builds the absentee report from attendance data.
    /// Rules:
    ///  - Only services for which a summary exists in the report range are counted.
    ///  - A member is only eligible for services on or after their membership start date.
    ///  - Excused services are removed from the denominator.
    ///  - Members with no eligible services are omitted.
    ///  - Inactive members are excluded unless explicitly requested.
    /// </summary>
    public static class AbsenteeReportCalculator
    {
        public static List<AbsenteeReportRow> Calculate(
            IReadOnlyCollection<AbsenteeServiceInstance> servicesInScope,
            IReadOnlyCollection<AbsenteeMemberInfo> members,
            IReadOnlyCollection<AbsenteeAttendanceFact> attendanceFacts,
            double thresholdPercent,
            bool includeInactive = false)
        {
            var rows = new List<AbsenteeReportRow>();
            if (servicesInScope.Count == 0)
                return rows;

            var attendanceByMember = attendanceFacts
                .GroupBy(a => a.MemberId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var member in members)
            {
                if (!member.IsActive && !includeInactive)
                    continue;

                var joinDate = member.MembershipStartDate.Date;
                var eligibleKeys = servicesInScope
                    .Where(s => s.ServiceDate.Date >= joinDate)
                    .Select(s => (s.ServiceDate.Date, s.ServiceType))
                    .ToHashSet();

                if (eligibleKeys.Count == 0)
                    continue;

                attendanceByMember.TryGetValue(member.Id, out var memberFacts);

                int present = 0;
                int excused = 0;
                if (memberFacts != null)
                {
                    foreach (var fact in memberFacts)
                    {
                        if (!eligibleKeys.Contains((fact.ServiceDate.Date, fact.ServiceType)))
                            continue;
                        if (fact.Status == AttendanceStatus.Present)
                            present++;
                        else if (fact.Status == AttendanceStatus.Excused)
                            excused++;
                    }
                }

                int eligible = eligibleKeys.Count - excused;
                if (eligible <= 0)
                    continue;

                double percentage = present * 100.0 / eligible;
                if (percentage >= thresholdPercent)
                    continue;

                rows.Add(new AbsenteeReportRow(
                    member.FullName,
                    present,
                    excused,
                    eligible,
                    Math.Round(percentage, 1, MidpointRounding.AwayFromZero)));
            }

            return rows
                .OrderBy(r => r.AttendancePercentage)
                .ThenBy(r => r.FullName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
