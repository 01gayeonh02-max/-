using System;
using System.Threading.Tasks;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// 다른 집끼리 "참가 코드"로 만나게 해 주는 중계(Unity Relay). 방장이 중계 서버에 자리를 잡으면 여섯 글자 코드가 나오고,
    /// 다른 사람은 그 코드만 적으면 들어온다(공유기 설정도, 따로 깔 프로그램도 없다). 로그인은 이름 없는 익명 계정으로 저절로 한다.
    /// 이 프로젝트가 Unity Cloud 에 연결돼 있어야 한다(Edit > Project Settings > Services). 안 돼 있으면 까닭을 돌려주고,
    /// 부르는 쪽(BukchonSession)이 예전처럼 주소로 여는 방으로 물러난다. 게임 규칙·주고받는 내용은 그대로다(길만 중계를 거친다).
    /// </summary>
    public static class DuskRelay
    {
        /// <summary>참가 코드처럼 생겼는가(글자·숫자 여섯 자. 주소에는 점이 있다).</summary>
        public static bool LooksLikeCode(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length != 6) return false;
            foreach (char c in text) if (!(c >= '0' && c <= '9') && !(c >= 'A' && c <= 'Z') && !(c >= 'a' && c <= 'z')) return false;
            return true;
        }

        /// <summary>이 빌드가 Unity Cloud 프로젝트에 연결돼 있는가.</summary>
        public static bool Linked => !string.IsNullOrEmpty(Application.cloudProjectId);

        static async Task SignIn()
        {
            if (!Linked) throw new InvalidOperationException("이 프로젝트가 Unity Cloud 에 연결되어 있지 않습니다.");
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();
                // 한 PC에서 창을 여럿 띄워 검수할 때: 창마다 다른 사람으로 로그인한다(-duskProfile 이름)
                var args = Environment.GetCommandLineArgs();
                for (int i = 0; i + 1 < args.Length; i++)
                    if (string.Equals(args[i], "-duskProfile", StringComparison.OrdinalIgnoreCase)) options.SetProfile(args[i + 1]);
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        /// <summary>방장: 손님 guests 명이 들어올 자리를 잡고 참가 코드를 받는다. 실패하면 error 에 까닭.</summary>
        public static async Task<(RelayServerData data, string code, string error)> Host(int guests)
        {
            try
            {
                await SignIn();
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(Mathf.Max(1, guests));
                string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                return (allocation.ToRelayServerData("dtls"), code, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DuskRelay] 참가 코드를 받지 못했습니다: " + e.Message);
                return (default, "", Explain(e));
            }
        }

        /// <summary>참가자: 참가 코드로 방장의 자리를 찾는다. 실패하면 error 에 까닭.</summary>
        public static async Task<(RelayServerData data, string error)> Join(string code)
        {
            try
            {
                await SignIn();
                JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync((code ?? "").Trim().ToUpperInvariant());
                return (allocation.ToRelayServerData("dtls"), null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DuskRelay] 참가 코드로 들어가지 못했습니다: " + e.Message);
                return (default, Explain(e));
            }
        }

        static string Explain(Exception e)
        {
            if (!Linked) return "이 프로젝트가 Unity Cloud 에 연결되지 않아 참가 코드를 쓸 수 없습니다.";
            string text = e.Message ?? "";
            if (text.IndexOf("join code", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("bad request", StringComparison.OrdinalIgnoreCase) >= 0)
                return "그 참가 코드의 방을 찾지 못했습니다. 코드를 다시 확인하세요(방장이 방을 닫으면 코드도 사라집니다).";
            return "중계 서버에 닿지 못했습니다. 인터넷 연결을 확인하세요. (" + (text.Length > 70 ? text.Substring(0, 70) : text) + ")";
        }
    }
}
