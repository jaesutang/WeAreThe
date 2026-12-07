using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Firestore REST API로 users/{uid} 문서를 가져와 커스텀(equipped) 데이터를 콘솔에 출력.
/// SDK 불필요 — UnityWebRequest만 사용.
/// </summary>
public class FirestoreUserLoader : MonoBehaviour
{
    [Header("Firebase 설정 (Firebase 콘솔 > 프로젝트 설정에서 확인)")]
    [SerializeField] private string projectId = "여기에-프로젝트-ID";
    [SerializeField] private string apiKey = "여기에-웹-API-키";

    [Header("Firestore 경로")]
    [SerializeField] private string databaseId = "ai-studio-ca606be5-e06f-4f73-a9c1-c08da245c67d";
    [SerializeField] private string collection = "users";

    public void LoadUser(string uid)
    {
        StartCoroutine(FetchUserDocument(uid));
    }

    IEnumerator FetchUserDocument(string uid)
    {
        string url = $"https://firestore.googleapis.com/v1/projects/{projectId}" +
                     $"/databases/{databaseId}/documents/{collection}/{uid}?key={apiKey}";

        Debug.Log($"[Firestore] 조회 시작: {collection}/{uid}");

        using (var req = UnityWebRequest.Get(url))
        {
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[Firestore] 조회 실패 ({req.responseCode}): {req.error}\n{req.downloadHandler.text}");
                yield break;
            }

            string json = req.downloadHandler.text;
            Debug.Log($"[Firestore] 원본 응답:\n{json}");
            PrintEquipped(json);
        }
    }

    /// <summary>
    /// Firestore REST 응답에서 character_config 맵의 stringValue 필드들을 추출해 출력.
    /// (외부 라이브러리 없이 간단 파싱 — 테스트용)
    /// </summary>
    void PrintEquipped(string json)
    {
        // 기본 정보도 출력
        string nickname = ExtractStringValue(json, "nickname");
        if (nickname != null) Debug.Log($"[사용자] nickname: {nickname}");

        int eqIdx = json.IndexOf("\"character_config\"");
        if (eqIdx < 0)
        {
            Debug.LogWarning("[Firestore] character_config 필드가 없습니다. 위 원본 응답에서 실제 필드명을 확인하세요.");
            return;
        }

        // character_config mapValue 블록 범위 대략 추출
        string block = json.Substring(eqIdx);
        int depth = 0, end = 0;
        bool started = false;
        for (int i = 0; i < block.Length; i++)
        {
            if (block[i] == '{') { depth++; started = true; }
            else if (block[i] == '}') { depth--; if (started && depth == 0) { end = i; break; } }
        }
        if (end > 0) block = block.Substring(0, end);

        Debug.Log("===== 캐릭터 커스텀 정보 (character_config) =====");
        foreach (var kv in ExtractAllFields(block))
            Debug.Log($"  {kv.Key}: {kv.Value}");
        Debug.Log("=============================================");
    }

    /// <summary>
    /// 블록 안의 모든 "키": { "xxxValue": 값 } 쌍을 추출 (map 내부 필드 전부 출력용)
    /// </summary>
    System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>> ExtractAllFields(string block)
    {
        var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>();
        var regex = new System.Text.RegularExpressions.Regex(
            "\"(\\w+)\"\\s*:\\s*\\{\\s*\"(stringValue|integerValue|doubleValue|booleanValue)\"\\s*:\\s*\"?([^\",}\\s]+)\"?");
        foreach (System.Text.RegularExpressions.Match m in regex.Matches(block))
        {
            string key = m.Groups[1].Value;
            if (key == "fields" || key == "mapValue" || key == "character_config") continue;
            list.Add(new System.Collections.Generic.KeyValuePair<string, string>(key, m.Groups[3].Value));
        }
        return list;
    }

    string ExtractStringValue(string json, string fieldName)
    {
        int idx = json.IndexOf($"\"{fieldName}\"");
        if (idx < 0) return null;
        int svIdx = json.IndexOf("\"stringValue\"", idx);
        if (svIdx < 0) return null;
        int colon = json.IndexOf(':', svIdx);
        int q1 = json.IndexOf('"', colon + 1);
        int q2 = json.IndexOf('"', q1 + 1);
        return json.Substring(q1 + 1, q2 - q1 - 1);
    }
}
