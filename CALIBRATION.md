# Geomagic Touch tip offset calibration

## 준비

- 펜촉이 미끄러지지 않도록 작은 divot 또는 원뿔형 고정점을 준비한다.
- Unity에서 Exp1 Scene을 실행하고 Geomagic Touch 연결 로그를 확인한다.
- 이 기능은 개발자 단축키로만 표시되며 실험 참가자 UI에는 나타나지 않는다.

## Pivot calibration

1. 펜촉을 divot에 고정한다.
2. `F9`를 눌러 수집을 시작한다.
3. 펜촉 위치는 움직이지 않고 스타일러스의 pitch/yaw를 여러 방향으로 천천히 회전한다. roll 회전은 수집 다양성으로 계산하지 않는다.
4. 화면에서 다음 두 조건을 모두 채운다.
   - 채택 샘플 `200/200` 이상
   - 자세 범위(콘 반각) `30°/30°` 이상
5. `F9`를 다시 눌러 풀이한다.
6. RMS가 `3 mm` 이하면 성공하며 결과는 `Assets/StreamingAssets/tip_calibration.json`에 저장된다. 실패하면 펜촉 고정과 자세 범위를 확인한 뒤 다시 수집한다.

앱 시작 시 유효한 JSON이 있으면 자동 적용한다. 파일이 없거나 RMS 기준을 넘으면 경고를 출력하고 기존 gimbal 위치 동작으로 fallback한다.

성공한 새 결과를 저장하기 전에 기존 `tip_calibration.json`은 `Assets/StreamingAssets/tip_calibration_history/`에 자동 백업된다. `F8`을 누르면 가장 최근의 유효한 펜촉 calibration 이력을 복원한다. 펜촉 오프셋이 바뀌면 보드 네 모서리는 한 번 다시 지정해야 한다.

## 전체 calibration 프로필

- Exp1과 Exp2는 동일한 `shared_calibration_best.json`을 시작 시 자동으로 불러온다.
- 현재 공용 best는 Exp2의 `calibration_20260727_141021_366.json` 프로필이다. 펜촉 오프셋, 네 모서리, 중앙 검증 및 3×3 piecewise 보정 격자가 함께 저장되어 있다.
- 현재 상태가 잘 맞을 때 어느 Scene에서든 `F5`를 누르면 그 상태를 새로운 공용 best로 저장한다. 기존 best는 `.previous` 파일로 한 단계 백업된다.
- 이후 calibration이 어긋나면 어느 Scene에서든 `F6`을 눌러 공용 best를 즉시 복원한다.
- 실행 시에는 `Application.persistentDataPath/CalibrationProfiles/shared_calibration_best.json`을 우선 사용하고, 파일이 없으면 프로젝트의 `Assets/StreamingAssets/shared_calibration_best.json`을 사용한다.
- PlayerPrefs가 삭제되어도 공용 best 파일에서 자동 복원된다.

## 사후 화면 XY 보정

Exp1과 Exp2에서 동일하게 사용할 수 있다.

1. 보정된 펜촉을 화면의 기준 위치에 놓고 `F10`을 누른다.
2. 방향키로 화면상 펜 위치를 실제 펜촉 위치에 맞춘다.
   - 기본 이동: `1.0 mm`
   - `Shift` + 방향키: `0.1 mm`
   - `Ctrl` + 방향키: `5.0 mm`
3. `Enter` 또는 `F10`을 눌러 저장한다. 이 결과는 공용 best에 반영되어 Exp1과 Exp2가 함께 사용한다.
4. 저장하지 않고 원래 값으로 돌아가려면 `Esc`를 누른다.

## 기록

- `*_haptic_stream.csv` 마지막에 `tip_x,tip_y,tip_z`가 추가되며 단위는 디바이스 로컬 좌표계의 mm이다.
- 각 캘리브레이션 시도 결과는 `*_log.csv`에 `TIP_CALIBRATION` 이벤트로 한 번 기록된다.

## 구현상 주의

- 자세는 raw gimbal angle FK가 아니라 Haptics Direct `getTransform()`의 완성된 end-effector 행렬을 사용한다.
- `p_tip = p_gimbal + R_gimbal d`는 Unity world 변환 전에 디바이스 로컬 mm 단계에서 계산한다.
- 제공된 `HapticsDirect.dll`은 native servo 소스와 tip-offset API를 제공하지 않는다. 따라서 native spring 자체는 기존 servo에서 실행되고, Unity 래퍼가 각 `FixedUpdate`에 `anchor_gimbal = target_tip - R_gimbal d`를 갱신한다.
- 정전식 터치 착수 샘플링과 오목 착수 판정은 기존 gimbal 기반 경로를 그대로 사용한다.
