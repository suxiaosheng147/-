using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NetSDKCS
{
    //错误提示
    public class GetError
    {
        //获取最后一次的错误代码
        public static int GetLastErrorCode()
        {
            int errCode = OriginalSDK.CLIENT_GetLastError();
            return errCode;
        }
        //根据错误代码获取错误信息
        public static string ErrorMessage()
        {
            int errCode = GetLastErrorCode();
            string msg = (string)GetValueByKey<int, string>(ErrCodeDictionary.errCodeMessages, errCode);
            if (msg == null)
            {
                msg = errCode.ToString();
            }
            return msg;
        }
        //根据Key获取Value
        public static object GetValueByKey<T1, T2>(List<ErrCodeMessage<int, string>> list, T1 key)
        {
            ErrCodeMessage<int, string> result = list.FirstOrDefault(w => w.Key.Equals(key));
            if (result == null)
                return null;
            return result.Value;
        }
        public class ErrCodeMessage<TKey, TValue>
        {
            public TKey Key;
            public TValue Value;
        }
        //错误信息字典
        public class ErrCodeDictionary
        {
            public static List<ErrCodeMessage<int, string>> errCodeMessages = new List<ErrCodeMessage<int, string>>
            {
                new ErrCodeMessage<int, string>{Key=0,Value="没有错误"},
                new ErrCodeMessage<int, string>{Key=-1,Value="未知错误"},
                new ErrCodeMessage<int, string>{Key=-2147483647,Value="系统出错"},
                new ErrCodeMessage<int, string>{Key=-2147483646,Value="网络错误，可能是因为网络超时"},
                new ErrCodeMessage<int, string>{Key=-2147483645,Value="设备协议不匹配"},
                new ErrCodeMessage<int, string>{Key=-2147483644,Value="句柄无效"},
                new ErrCodeMessage<int, string>{Key=-2147483643,Value="打开通道失败"},
                new ErrCodeMessage<int, string>{Key=-2147483642,Value="关闭通道失败"},
                new ErrCodeMessage<int, string>{Key=-2147483641,Value="用户参数不合法"},
                new ErrCodeMessage<int, string>{Key=-2147483640,Value="SDK初始化出错"},
                new ErrCodeMessage<int, string>{Key=-2147483639,Value="SDK清理出错"},
                new ErrCodeMessage<int, string>{Key=-2147483627,Value="对返回数据的校验出错"},
                new ErrCodeMessage<int, string>{Key=-2147483623,Value="无操作权限"},
                new ErrCodeMessage<int, string>{Key=-2147483570,Value="数据过长"},
                new ErrCodeMessage<int, string>{Key=-2147483569,Value="设备不支持该操作"},
                new ErrCodeMessage<int, string>{Key=-2147483568,Value="设备资源不足"},
                new ErrCodeMessage<int, string>{Key=-2147483567,Value="服务器已经启动"},
                new ErrCodeMessage<int, string>{Key=-2147483566,Value="服务器尚未成功启动"},
                new ErrCodeMessage<int, string>{Key=-2147483565,Value="输入序列号有误"},
                new ErrCodeMessage<int, string>{Key=-2147483562,Value="输入密码错误超过限制次数"},
                new ErrCodeMessage<int, string>{Key=-2147483548,Value="密码不正确"},
                new ErrCodeMessage<int, string>{Key=-2147482620,Value="图片大小超限"},
                new ErrCodeMessage<int, string>{Key=-2147482619,Value="用户ID不存在"},
                new ErrCodeMessage<int, string>{Key=-2147482618,Value="照片特征值提取失败"},
                new ErrCodeMessage<int, string>{Key=-2147482617,Value="照片已存在"},
                new ErrCodeMessage<int, string>{Key=-2147482616,Value="照片数量超过上限"},
                new ErrCodeMessage<int, string>{Key=-2147482615,Value="通道已经打开"},
                new ErrCodeMessage<int, string>{Key=-2147482614,Value="创建套接字失败"},
                new ErrCodeMessage<int, string>{Key=-2147482613,Value="通道号错误"},
                new ErrCodeMessage<int, string>{Key=-2147482612,Value="图片格式错误"},
                new ErrCodeMessage<int, string>{Key=-2147482611,Value="内部错误"},
                new ErrCodeMessage<int, string>{Key=-2147482610,Value="获取设备ID失败"},
                new ErrCodeMessage<int, string>{Key=-2147482599,Value="批量添加人脸停止"},
                new ErrCodeMessage<int, string>{Key=-2147482598,Value="批量添加人脸失败"},
                new ErrCodeMessage<int, string>{Key=-2147482595,Value="无图片数据"},
                new ErrCodeMessage<int, string>{Key=-2147482593,Value="设置配置失败"},
                new ErrCodeMessage<int, string>{Key=-2147482592,Value="图片文件打开失败"},
                new ErrCodeMessage<int, string>{Key=-2147482591,Value="图片文件读取失败"},
                new ErrCodeMessage<int, string>{Key=-2147482590,Value="图片文件写入失败"},
                new ErrCodeMessage<int, string>{Key=-2147482589,Value="图片分辨率异常"},
                new ErrCodeMessage<int, string>{Key=-2147482588,Value="图片像素异常"},
                new ErrCodeMessage<int, string>{Key=-2147482587,Value="图片大小不对"},
                new ErrCodeMessage<int, string>{Key=-2147482575,Value="图片写入失败"},
                new ErrCodeMessage<int, string>{Key=-2147482574,Value="超出人脸库空间大小限制"},
                new ErrCodeMessage<int, string>{Key=-2147482573,Value="超出人脸库图片数量限制"},
                new ErrCodeMessage<int, string>{Key=-2147482572,Value="人脸库不存在"},
                new ErrCodeMessage<int, string>{Key=-2147482570,Value="删除原人脸库数据失败"},
                new ErrCodeMessage<int, string>{Key=-2147482512,Value="设备返回错误码：人脸无效"},
                new ErrCodeMessage<int, string>{Key=-2147482515,Value="设备返回错误码：参数无效"},
                new ErrCodeMessage<int, string>{Key=-2147482511,Value="设备返回错误码：卡无效"},
                new ErrCodeMessage<int, string>{Key=-2147482510,Value="设备返回错误码：用户无效"},
                new ErrCodeMessage<int, string>{Key=-2147482503,Value="清除人脸数据失败"},
                new ErrCodeMessage<int, string>{Key=-2147482502,Value="清除卡数据失败"},
                new ErrCodeMessage<int, string>{Key=-2147482499,Value="下发卡或指纹时，数据重复"},
                new ErrCodeMessage<int, string>{Key=-2147482497,Value="超过个人最大卡片记录数"},
                new ErrCodeMessage<int, string>{Key=-2147482491,Value="找不到该SN对应的通道"},
                new ErrCodeMessage<int, string>{Key=-2147482486,Value="卡号已存在"},
                new ErrCodeMessage<int, string>{Key=-2147482469,Value="写入失败"},
                new ErrCodeMessage<int, string>{Key=-2147482557,Value="设备组件工厂获取组件实例失败"},
                new ErrCodeMessage<int, string>{Key=-2147482556,Value="设备业务请求不被接受"},
                new ErrCodeMessage<int, string>{Key=-2147482555,Value="设备已经在处理请求，不接受重复请求"},
                new ErrCodeMessage<int, string>{Key=-2147482554,Value="设备资源不足"},
                new ErrCodeMessage<int, string>{Key=-2147482553,Value="设备业务超时"},
                new ErrCodeMessage<int, string>{Key=-2147482552,Value="设备接收过多请求"},
                new ErrCodeMessage<int, string>{Key=-2147482551,Value="设备未准备就绪，不接受业务请求"},
                new ErrCodeMessage<int, string>{Key=-2147482492,Value="用户编号不规范"},
                new ErrCodeMessage<int, string>{Key=-2147482569,Value="设备解析协议错误"},
                new ErrCodeMessage<int, string>{Key=-2147482568,Value="设备返回无效请求"},
                new ErrCodeMessage<int, string>{Key=-2147482567,Value="设备内部错误"},
                new ErrCodeMessage<int, string>{Key=-2147482566,Value="设备内部请求超时"},
                new ErrCodeMessage<int, string>{Key=-2147482565,Value="设备保活失败"},
                new ErrCodeMessage<int, string>{Key=-2147482564,Value="设备网络错误"},
                new ErrCodeMessage<int, string>{Key=-2147482563,Value="设备内部未知错误"},
                new ErrCodeMessage<int, string>{Key=-2147483622,Value="暂时无法执行"},
                new ErrCodeMessage<int, string>{Key=-2147483502,Value="用户已存在"},
                new ErrCodeMessage<int, string>{Key=-2147483501,Value="用户不存在"},
                new ErrCodeMessage<int, string>{Key=-2147483225,Value="入参的dwsize字段出错"},
                new ErrCodeMessage<int, string>{Key=-2147483223,Value="部分过程执行失败"},
                new ErrCodeMessage<int, string>{Key=-2147483137,Value="设备忙"},
                new ErrCodeMessage<int, string>{Key=-2147483132,Value="数据发送失败"},
                //new ErrCodeMessage<int, string>{Key=1,Value=""},
                //new ErrCodeMessage<int, string>{Key=1,Value=""},
                //new ErrCodeMessage<int, string>{Key=1,Value=""},
            };
        }


        private static string GetFailCodeMsg(EM_FAILCODE em)
        {
            string failMsg = "";
            switch (em)
            {
                case EM_FAILCODE.NOERROR:
                    break;
                case EM_FAILCODE.UNKNOWN:
                    failMsg = "UNKNOWN(未知错误)";
                    break;
                case EM_FAILCODE.INVALID_PARAM:
                    failMsg = "INVALID_PARAM(参数错误)";
                    break;
                case EM_FAILCODE.INVALID_PASSWORD:
                    failMsg = "INVALID_PASSWORD(无效密码)";
                    break;
                case EM_FAILCODE.INVALID_FP:
                    failMsg = "INVALID_FP(无效指纹数据)";
                    break;
                case EM_FAILCODE.INVALID_FACE:
                    failMsg = "INVALID_FACE(无效人脸数据)";
                    break;
                case EM_FAILCODE.INVALID_CARD:
                    failMsg = "INVALID_CARD(无效卡数据)";
                    break;
                case EM_FAILCODE.INVALID_USER:
                    failMsg = "INVALID_USER(无效人数据)";
                    break;
                case EM_FAILCODE.FAILED_GET_SUBSERVICE:
                    failMsg = "FAILED_GET_SUBSERVICE(能力集子服务获取失败)";
                    break;
                case EM_FAILCODE.FAILED_GET_METHOD:
                    failMsg = "FAILED_GET_METHOD(获取组件的方法集失败)";
                    break;
                case EM_FAILCODE.FAILED_GET_SUBCAPS:
                    failMsg = "FAILED_GET_SUBCAPS(获取资源实体能力集失败)";
                    break;
                case EM_FAILCODE.ERROR_INSERT_LIMIT:
                    failMsg = "ERROR_INSERT_LIMIT(已达插入上限)";
                    break;
                case EM_FAILCODE.ERROR_MAX_INSERT_RATE:
                    failMsg = "ERROR_MAX_INSERT_RATE(已达最大插入速度)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_FP:
                    failMsg = "FAILED_ERASE_FP(清除指纹数据失败)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_FACE:
                    failMsg = "FAILED_ERASE_FACE(清除人脸数据失败)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_CARD:
                    failMsg = "FAILED_ERASE_CARD(清除卡数据失败)";
                    break;
                case EM_FAILCODE.NO_RECORD:
                    failMsg = "NO_RECORD(没有记录)";
                    break;
                case EM_FAILCODE.NOMORE_RECORD:
                    failMsg = "NOMORE_RECORD(查找到最后，没有更多记录)";
                    break;
                case EM_FAILCODE.RECORD_ALREADY_EXISTS:
                    failMsg = "RECORD_ALREADY_EXISTS(下发卡或指纹时，数据重复)";
                    break;
                case EM_FAILCODE.MAX_FP_PERUSER:
                    failMsg = "MAX_FP_PERUSER(超过个人最大指纹记录数)";
                    break;
                case EM_FAILCODE.MAX_CARD_PERUSER:
                    failMsg = "MAX_CARD_PERUSER(超过个人最大卡片记录数)";
                    break;
                case EM_FAILCODE.EXCEED_MAX_PHOTOSIZE:
                    failMsg = "EXCEED_MAX_PHOTOSIZE(超出最大照片大小)";
                    break;
                case EM_FAILCODE.INVALID_USERID:
                    failMsg = "INVALID_USERID(用户ID无效(未找到客户))";
                    break;
                case EM_FAILCODE.EXTRACTFEATURE_FAIL:
                    failMsg = "EXTRACTFEATURE_FAIL(提取人脸特征失败)";
                    break;
                case EM_FAILCODE.PHOTO_EXIST:
                    failMsg = "PHOTO_EXIST(人脸照片已存在)";
                    break;
                case EM_FAILCODE.PHOTO_OVERFLOW:
                    failMsg = "PHOTO_OVERFLOW(超出最大人脸照片数)";
                    break;
                case EM_FAILCODE.INVALID_PHOTO_FORMAT:
                    failMsg = "INVALID_PHOTO_FORMAT(照片格式无效)";
                    break;
                case EM_FAILCODE.EXCEED_ADMINISTRATOR_LIMIT:
                    failMsg = "EXCEED_ADMINISTRATOR_LIMIT(超出管理员人数限制)";
                    break;
                default:
                    failMsg = "UNKNOWN(未知错误)";
                    break;
            }
            return failMsg;
        }
    }
}
