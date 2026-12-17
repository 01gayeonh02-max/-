# 북촌 양복점 세트 · 전차 내부 — 출처와 제작 과정

2026-12-06. 새 외형·재질을 손으로 그리거나 모델링하지 않았다. 모든 표면은 **로컬 TripoSR**(CPU, 계정·결제 없음) 복원물이며,
Blender에서는 자르기·맞춤 배치·거울 복제·절단면 닫기·색 굽기만 했다. 손으로 추가한 것은 유리판(평면 사각형)뿐이다.

## 1. TripoSR 입력과 생성물 (모두 이 폴더)

| 생성물 (`*-Tripo.ply`) | 입력 (`*-Tripo-input.png`) | 입력의 출처 | 면 수 | 쓰인 곳 |
|---|---|---|---|---|
| `TailorFront` | 레퍼런스 `01-storefront.png`의 (12,100)–(552,528) 잘라낸 부분. 간판·사람은 범위 밖 | 사용자가 준 레퍼런스 사진 | 128,266 | 양복점 앞벽: 고정 틀, 열리는 문짝 |
| `TailorMirror` | 레퍼런스 `04-fitting-corner.png`의 (70,45)–(350,352), 거울만 다각형으로 남김 | 사용자가 준 레퍼런스 사진 | 195,024 | 3면 전신거울 |
| `TailorBoltShelf` | `shops/VARCO-Shops.png`의 (166,438)–(366,652) | 프로젝트의 승인된 VARCO 그림 | 142,220 | 낮은 원단 진열대 2, 높은 원단 선반(2단), **전차 내부 널판** |
| `TailorCuttingTable` | `shops/VARCO-Shops.png`의 (488,640)–(768,864), 탁자만 다각형으로 남김 | 프로젝트의 승인된 VARCO 그림 | 61,836 | 가운데 재단대, 뒤쪽 재단 카운터 |
| `BukchonNavyWoolBolt.fbx` (+`.blend`, `Color.png`, `NavyWoolBolt-Tripo-input.png`) | VARCO 양복점 그림의 원단 | Codex가 TripoSR로 복원해 Blender로 정리(1,250 삼각형, 256px) | 1,250 (놓을 때 320으로 줄임) | 재단대·진열대 위에 놓인 원단 롤 12개 |

- 생성 스크립트 `tripo_tailor.py`(해상도 192, 정점 색 포함), 기록 `tripo-log.jsonl`. 원본 작업 폴더: Codex `work/tailor-redesign/tripo/`.
- 레퍼런스 `02-tailor-layout.png`(배치 스케치), `05-tailor-materials.png`(어두운 녹색·월넛)는 배치와 벽 색을 정하는 데만 봤고 입력으로 쓰지 않았다.
- 레퍼런스 `03-tram-interior.png`는 사람이 벤치를 가려 TripoSR 입력으로 쓸 수 없었다. 전차 내부는 위 `TailorBoltShelf`의 널판 윗면을 재사용했다(3절).

## 2. 양복점 세트 — `build_tailor_set.py` → `BukchonTailorSet.blend`

`blender -b -P build_tailor_set.py [-- --preview]`

| 단계 | 한 일 |
|---|---|
| 앞벽 | 복원물 앞면 0.15 깊이만 남김 → 집 2의 개구부(가로 −2.025…4.07 m, 높이 0.57…2.83 m)에 맞춤. 문짝은 기존 출입구 충돌 폭(1.625 m) 그대로. `front_openings.py`가 입력 그림에서 찾은 유리 자리 7곳(`front-openings.json`)을 직선으로 잘라냄 → 문짝을 틀에서 분리 → 절단면을 벽 두께 가운데로 닫음 → 같은 면을 거울 복제해 실내 쪽 면으로 씀 |
| 가구 | 각 복원물을 바닥 사각형이 가장 작아지게 돌려 세우고, 방 치수에 맞춰 늘림. 물건이 놓이는 윗면은 정확히 수평(진열대·카운터 1.23 m = 줍기 자리 높이, 재단대 1.15 m = 재봉틀 자리 높이). 재단대는 사진에 안 찍힌 뒤쪽이 가늘게 복원돼, 찍힌 쪽 62 %를 거울 복제해 채움 |
| 색 | 줄이기 전 복원물의 정점 색을 줄인 메시에 구움(Cycles EMIT, selected-to-active). 네 조각이 **한 장**(`BukchonTailorSetColor.png`, 1024², DXT1 약 1.4 MB)을 나눠 씀. 복원물의 색 간격이 2–3 cm라 그 이상 해상도는 담을 정보가 없음 |
| 유리 | 창 6·문 1·거울 1의 평면 사각형. 재질 `BukchonTailorGlass` 하나 |
| 출력 | `Assets/BlurryMemory/BukchonDusk/Tailor/BukchonTailorSet.fbx` (골목 좌표계 그대로, 씬 원점에 둠) — `TailorSet` 32,618 / `TailorDoorLeaf` 6,450 / `TailorWoolBolts` 3,840(롤 하나 320) / 유리 16 삼각형. 수치 `tailor-set-report.json`. 줄인 조각 모음 `TailorTripoPieces.blend` |

골목 쪽 변경(`../build_alley.py`, `add_hanok`·`fit_open_hanok`): 집 2 앞벽의 1–3번 칸(문지방 보와 도리 사이)을 비움, 옛 진열대·작업대 상자 모양은 집 2에서만 만들지 않음, 충돌 상자를 새 가구에 맞춤(재단대·거울·높은 선반). 기둥·보·계단·간판(`ShopSignTailor`)·줍기 자리(`PickupShelf_02_*`)·`ShopProp_02`·`ShopStock_02_*` 위치는 그대로다.

Unity 재질(`Tailor/*.mat`): `BukchonTailorSet`(무광, 반사 하이라이트 끔, 색조 0.50/0.455/0.42로 어둡게) · `BukchonNavyWoolBolt`(무광 천) · `BukchonTailorGlass`(투명, 매끈함 0.40, 하늘 반사 끔 — 등불·낮은 해가 닿는 자리만 반짝임) · 벽 `Materials/TailorShopWalls` 색조 0.56/0.70/0.58 → 0.25/0.37/0.29(어두운 녹색). 문은 `Scripts/DuskSwingDoor.cs`(경첩 회전, 충돌체 없음).

## 3. 전차 내부 — `../tram/build_tram_interior.py` → `../tram/BukchonTramInterior.blend`

`blender -b ../tram/BukchonVintageTram.blend -P ../tram/build_tram_interior.py [-- --preview]`

- 차체(`BukchonVintageTram`, 사용자의 VARCO GLB)는 **건드리지 않았다.** 차체 안쪽을 광선으로 재서(바닥 0.88, 천장 2.81, 벽 ±0.80, 좌석 턱 ±0.29·높이 1.14) 그 치수에 맞춘다.
- `TailorBoltShelf`의 널판 윗면을 직사각형으로 다듬은 한 조각을 반복해: 양옆 좌석 턱을 앉는 높이(0.42 m)로 덮은 **나무 벤치**(윗면·앞면·끝면), 가운데 **통로** 바닥 널, 지붕 곡면을 따라가는 **나무 천장**.
- 텍스처는 새로 만들지 않았다. 양복점 한 장을 같이 쓰고, 재질만 `BukchonTramWood`(같은 텍스처, 밝은 색조)로 따로 둔다. 출력 `Tailor/BukchonTramInterior.fbx` 2,976 삼각형. 수치 `../tram/tram-interior-report.json`.

## 4. 검증 기록

`AgentScripts/claude/tailor/` (작업용): 선로 검사 `TrackEnvelope.cs`·결과는 Codex `work/tailor-redesign/track-envelope-{before,after}.json`, Play 검사 `PlayTrip.cs` → `out-playtrip.txt`, 승하차 `out-tramsolo.txt`, 화면 `shots-*`, 플레이어 빌드 검사 `qa/`.
