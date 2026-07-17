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

- 보드 네 모서리 calibration을 완료할 때마다 펜촉 오프셋과 네 모서리 좌표가 `Data/CalibrationProfiles/Exp1/`에 자동 이력 저장된다.
- 현재 상태가 잘 맞을 때 `F5`를 누르면 전체 상태를 `last_good.json`으로 별도 보관한다.
- 이후 calibration이 어긋나면 `F6`을 눌러 `last_good.json`의 펜촉 오프셋과 보드 네 모서리를 함께 복원한다.
- PlayerPrefs가 삭제된 경우에도 `last_good.json`이 있으면 시작 시 자동 복원을 시도한다.

## 잔차 확인

1. 성공한 캘리브레이션이 적용된 상태에서 펜촉을 다시 divot에 고정한다.
2. `F10`을 눌러 잔차 체크를 시작하고 pitch/yaw 방향으로 회전한다.
3. 화면의 `σ3D`가 `2 mm 이하`인지 확인한다.
4. `F10`을 다시 눌러 종료한다.

## 기록

- `*_haptic_stream.csv` 마지막에 `tip_x,tip_y,tip_z`가 추가되며 단위는 디바이스 로컬 좌표계의 mm이다.
- 각 캘리브레이션 시도 결과는 `*_log.csv`에 `TIP_CALIBRATION` 이벤트로 한 번 기록된다.

## 구현상 주의

- 자세는 raw gimbal angle FK가 아니라 Haptics Direct `getTransform()`의 완성된 end-effector 행렬을 사용한다.
- `p_tip = p_gimbal + R_gimbal d`는 Unity world 변환 전에 디바이스 로컬 mm 단계에서 계산한다.
- 제공된 `HapticsDirect.dll`은 native servo 소스와 tip-offset API를 제공하지 않는다. 따라서 native spring 자체는 기존 servo에서 실행되고, Unity 래퍼가 각 `FixedUpdate`에 `anchor_gimbal = target_tip - R_gimbal d`를 갱신한다.
- 정전식 터치 착수 샘플링과 오목 착수 판정은 기존 gimbal 기반 경로를 그대로 사용한다.
