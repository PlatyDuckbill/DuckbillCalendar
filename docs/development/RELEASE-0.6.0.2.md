# 0.6.0.2 배포 기록

게시: 2026-12-30T11:06:37Z / 2026-12-30 20:06:37 KST. 사용자 배포 지시에 따라 날짜 재클릭·인접 월 선택과 날짜 상세 디자인 개선을 함께 공개했다.

| 항목 | 값 |
|---|---|
| [공개 Release](https://github.com/PlatyDuckbill/DuckbillCalendar/releases/tag/v0.6.0.2) | ID503805098 · draft=false/prerelease=false |
| 빌드·태그 소스 | `10082f730a2d9750339da4fea65c20973d6b0f8c` |
| 고정 후보 | `artifacts/releases/0.6.0.2/20261230-110514` |
| ZIP | `DuckbillCalendar-0.6.0.2.zip` · 515,444바이트/11파일 |
| ZIP SHA256 | `223867daf12971a15c5e50489de79c54d8cdc8929362142b9abee64fb0c049a4` |
| 태그 아이콘 SHA256 | `31bd9f2c6613ed8f50e88480bb759ea094ab3a3583029085551a489fe88502b2` |
| 설치 원본 커밋 | `291d7c60c16b65cdfae508435b2d034cd66f236c` · repo/release.json |
| 공용 설치 목록 커밋 | `1141bc9f223cecb968746e18599709a85a0e8502` |
| [공용 동기화](https://github.com/PlatyDuckbill/DuckbillRepo/actions/runs/52737219773) | completed/success |
| [기존 정기 수집 최근 실행](https://github.com/PlatyDuckbill/DuckbillCalendar/actions/runs/52665272725) | completed/success · 이번 UI 배포에서 별도 수집을 실행하지 않음 |

## 변경과 검증

- 선택한 날짜를 다시 누르면 강조·날짜/이벤트 선택과 팝업을 해제한다. 팝업 바깥 클릭 전달과 버튼 release가 같은 날짜를 두 번 처리하지 않도록 했다. 다른 날짜는 한 번 클릭으로 전환한다.
- 2월 화면에서 1월31일·3월1일을 선택해도 표시 월은2월로 유지하고, 선택한 날짜의 일정을 표시한다. 휠·월 이동 버튼·오늘·검색과 알림의 명시적인 날짜 이동은 유지한다.
- 날짜 상세의 회색 제목 박스와 세로 강조선을 제거했다. 날짜·일정 추가를 상단에 배치하고 전장 아이콘과 본문 기준선을 맞췄다. 빈 날짜의 중복 구역 제목과 큰 추가 버튼을 정리하고 기간 중인 이벤트의 접기 행을 평평하게 다듬었다. 일정 추가는 인접 월의 선택 날짜도 정확히 편집기에 전달한다.
- KR API15.0.4.1 참조로 Release 잠금 복원·빌드 경고0/오류0. Core347 / Infrastructure203 / Model170 / Native884 / 시간 입력 UI123 / 수집117 / CLI30 검사, 한국어 리소스271개와 게시→소비자→손상 유지→재시작 파이프라인을 통과했다.
- 실제 ImGui draw data를 스모크1060×720, 펄620×480/2배율로 렌더해 빈 날짜·일정 카드·전장 행과 버튼 배치를 확인했다. 정적 렌더는 게임 GPU/폰트 실기 검증을 대신하지 않는다.
- 깨끗한 소스 커밋에서 배포 파일을 만들고 실제 DLL/manifest/업데이트 내역 버전과 내장 리소스를 검사했다. 초안 업로드 크기·GitHub digest를 대조한 뒤 공개했다. 인증 없는 공개 다운로드의 SHA256·ZIP11파일과 개별 내부 해시·BUILD-INFO 소스/태그 일치·태그 아이콘을 검증했다.
- 공개 자산 검증 후에만 설치 원본을 게시했다. 공용 sync.ps1 및 -Check를 통과했고, 다른 플러그인 항목은 보존했다. 고정 커밋 및 실제 main 공개 목록의 Calendar22필드가 원본과 일치한다.
- 기존 calendar-data의 publicationSequence/content revision157 포인터와 payload의 해시·바이트 수·revision·운영 스키마를 실제 verify-current로 확인했다. 공개 일정 데이터와 수집 설정은 변경하지 않았다.

실제 Dalamud 설치·업데이트와 게임 내 팝업 디자인·날짜 클릭은 미확인이다. 게임을 자동으로 재로드하지 않았다.
