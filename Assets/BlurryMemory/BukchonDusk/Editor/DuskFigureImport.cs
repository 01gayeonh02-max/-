using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlurryMemory.EditorTools
{
    /// <summary>
    /// Resources/DuskFigure 의 Mixamo FBX(캐릭터 Figure 와 동작들)를 사람형(Humanoid)으로 들여온다.
    /// 동작은 파일 이름을 클립 이름으로 쓰고, 제자리에서 돌도록 뿌리 움직임을 자세에 굽는다.
    /// </summary>
    public sealed class DuskFigureImport : AssetPostprocessor
    {
        const string Folder = "/Resources/DuskFigure/";
        static readonly string[] Loops = { "Idle", "Walk", "Run", "Wave", "Clap", "Dance", "Think", "Cheer", "Beckon", "Surrender", "CrouchIdle", "CrouchWalk", "Dance2" };

        static readonly string[] Travels = { "Walk", "Run", "CrouchWalk" };

        bool Mine => assetPath.Contains(Folder) && assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!Mine) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;      // 색은 DuskVillager 가 자리마다 입힌다
            importer.importAnimation = Path.GetFileNameWithoutExtension(assetPath) != "Figure";
        }

        void OnPreprocessAnimation()
        {
            if (!Mine) return;
            var importer = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            bool loop = System.Array.IndexOf(Loops, name) >= 0;
            foreach (var clip in clips)
            {
                clip.name = name;
                clip.loopTime = loop;
                clip.lockRootRotation = true; clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true; clip.keepOriginalPositionY = true;
                // 걷기·달리기는 Mixamo 에서 앞으로 나아가는 동작으로 왔다: 그 이동을 자세에 굽지 않고 뿌리 움직임으로 두면
                // (DuskVillager 는 applyRootMotion 을 끈다) 제자리에서 걷는다. 굽으면 몸이 눈앞으로 달려 나갔다 되돌아온다.
                bool travels = System.Array.IndexOf(Travels, name) >= 0;
                clip.lockRootPositionXZ = !travels; clip.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
        }
    }
}
