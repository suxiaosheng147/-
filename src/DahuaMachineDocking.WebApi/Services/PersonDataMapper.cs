using DahuaMachineDocking.WebApi.Dtos;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// WebApi 请求模型 → 人员数据模型（PersonData）的转换。
    /// 设备下发统一只认 <see cref="PersonData"/>，各 API 请求模型在这里收口。
    /// </summary>
    internal static class PersonDataMapper
    {
        /// <summary>
        /// 人员下发请求 → 人员数据（仅人员基本信息，不含卡与人脸）
        /// </summary>
        public static PersonData FromIssueRequest(IssuePersonRequest request)
        {
            return new PersonData
            {
                // 无平台 dataId，用人员ID回传，便于失败时定位
                DataId = request.PersonId,
                PersonId = request.PersonId,
                Name = request.PersonName?.Trim() ?? string.Empty,
                Sex = request.Sex ?? true,
                ClassId = request.ClassId,
                Code = request.Code,
                Door = request.Door ?? 0,
                NTimeSectionNo = request.NTimeSectionNo?.Count > 0
                    ? request.NTimeSectionNo.ToList()
                    : [request.Door ?? 0],
                Method = PersonMethod.Add,
            };
        }

        /// <summary>
        /// 人员删除请求 → 人员数据
        /// </summary>
        public static PersonData FromDeleteRequest(DeletePersonRequest request)
        {
            return new PersonData
            {
                DataId = request.PersonId,
                PersonId = request.PersonId,
                Method = PersonMethod.Delete,
            };
        }
    }
}
