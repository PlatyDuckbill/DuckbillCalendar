# 0.6.0.1 배포 기록

게시: 2026-12-13T13:34:03Z / 2026-12-13 22:34:03 KST. 사용자 배포 지시에 따라 시간 입력 개선을 공개했다.

| 항목 | 값 |
|---|---|
| [공개 Release](https://github.com/PlatyDuckbill/DuckbillCalendar/releases/tag/v0.6.0.1) | ID480448903 · draft=false/prerelease=false |
| 빌드·태그 소스 | `ff3e0fc153732106b55c889cdc2bb61fc57e7119` |
| 고정 후보 | `artifacts/releases/0.6.0.1/20261213-133317` |
| ZIP | `DuckbillCalendar-0.6.0.1.zip` · 514,237바이트/11파일 |
| ZIP SHA256 | `cf79b950927a531acceebb60aceb7ec9f5c46403e9fb09e70cd2f84129c307f2` |
| 태그·ZIP 아이콘 SHA256 | `31bd9f2c6613ed8f50e88480bb759ea094ab3a3583029085551a489fe88502b2` |
| 설치 원본 커밋 | `f681a2b538e0e5c1811f72a6bad9c0999c4c6632` · repo/release.json |
| 공용 설치 목록 커밋 | `15339bbc3b36ce3b4f41e505d69796887744f063` |
| [공용 동기화](https://github.com/PlatyDuckbill/DuckbillRepo/actions/runs/49116226033) | completed/success |
| [수집 Actions](https://github.com/PlatyDuckbill/DuckbillCalendar/actions/runs/49116047903) | completed/success · 배포 소스 커밋에서 실행 |

개인 일정·이용권 만료 시각·충전 기준 시각·공격대 반복 등록에서 `2130`을 `21:30`, `930`을 `09:30`으로 인식한다. 기존 콜론 입력을 유지하며 `2400`, `2160`은 거부한다. 입력 안내와 오류 메시지에도 예시를 표시한다. 저장된 시각을 다시 편집하면 `HH:mm`으로 표시한다.

- KR API15.0.4.1 참조로 Release 잠금 복원·빌드 경고0/오류0. Core347 / Infrastructure203 / Model166 / Native863 / 시간 입력 UI123 / 수집117 / CLI30 검사와 한국어 리소스271개, 게시→소비자→손상 유지→재시작 파이프라인 검사를 통과했다.
- 기존 Model 검사에서 빠진 실제 테마 팔레트 참조를 연결하기 위해 팔레트 선언을 별도 파일로 옮겼다. 값과 동작은 유지했다. 업데이트 내역의 오래된 기대 버전을 최신 이력에 맞췄다.
- 깨끗한 소스 커밋에서 `prepare-release.ps1`로 ZIP을 만들었다. 업로드한 두 자산의 크기·GitHub digest를 확인한 후 공개했다. 공개 ZIP·체크섬·태그 아이콘을 인증 없이 다시 받아 원본 SHA256, payload 전 파일 해시, BUILD-INFO 소스, DLL/manifest/내역 버전과 필수 DLL을 검증한 뒤 설치 원본을 게시했다.
- DuckbillRepo `sync.ps1` 및 `-Check`를 통과했다. 고정 커밋과 실제 `main/pluginmaster.json` 모두 Calendar0.6.0.1의 전체22필드가 원본과 일치한다. Tweak0.5.1.0·Fisher0.10.7.2·Dock0.1.0.1은 유지했고 Relic 첫 배포 대기를 유지했다.
- 실제 플러그인 transport/workspace로 HTTPS 포인터·payload 해시/크기·운영 계약·캐시 재시작을 확인했다. revision104/128건, payload220,380바이트, SHA256 `69c07e0206f86e070c2944bbf50d214c53aea894ebfe1e2876c7922edf6b0ebf`. 수집 결과의 partial 상태를 전체 수집 성공으로 간주하지 않는다.
- 실제 Dalamud 설치/업데이트·게임 글꼴/DPI·인게임 입력 확인은 대기다. native 검사를 게임 실행으로 보고하지 않는다.

게시 영수증과 익명 다운로드·공용 목록 검증 근거는 `.cache/release-0.6.0.1/`에 보존한다. 기존 공개 태그와 ZIP은 변경하지 않았다.
