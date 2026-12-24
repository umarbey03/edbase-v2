<script lang="ts">
/**
 * Oxirgi ochilgan modul — sahifa nusxalaridan USTUN (modul darajasi).
 * Nega kerakligi: `openModuleId` izohida.
 */
let rememberedModuleId: number | null = null
</script>

<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { useRouter } from 'vue-router'

import {
  countsTowardProgress,
  useStudentCourse,
} from '@/features/student-course/model/useStudentCourse'
import CourseLessonPath from '@/features/student-course/ui/CourseLessonPath.vue'
import { useMySubscription } from '@/entities/subscription'
import { MascotAvatar, useStudentMood } from '@/features/mascot'
import type { MascotMood } from '@/features/mascot'
import { useStudentSchedule } from '@/features/student-schedule/model/useStudentSchedule'
import { useNow } from '@/shared/lib/use-now'
import type { CourseLessonDto } from '@/shared/types'
import { AppIcon, BaseButton } from '@/shared/ui'

/**
 * O'QUV — eski `#learn` bo'limi.
 *
 * Tuzilishi: kurs jarayoni doirasi -> modullar akkordeoni (ichida "ilon izi"
 * dars yo'lakchasi).
 *
 * ★ "Vazifa va testlar" tezkor havolalari BU SAHIFADA endi YO'Q — Bosh
 *   sahifaga ko'chirildi (`StudentHomePage.vue`). Sabab: dars bosilganda
 *   endi to'liq Dars Dashboard ochiladi (video + shu darsning
 *   vazifasi/testi/chati bitta joyda, `LessonDashboard`), ya'ni bu
 *   sahifaning o'zi asosiy yo'l bo'lib qoladi — pastdagi statik panel
 *   endi ikkilamchi va Bosh sahifada mantiqiyroq (guruhga bog'langan,
 *   darssiz vazifa/testlar uchun yagona qolgan kirish nuqtasi).
 *
 * ★ 2026-10-29: DARS MODALDA EMAS, O'Z MARSHRUTIDA (`student-lesson`,
 *   audit 2.4-d) — tugun bosilganda `router.push`, ya'ni "orqaga" tugmasi
 *   shu sahifaga qaytaradi va darsga havola berish mumkin. Sabab:
 *   `StudentLessonPage.vue` boshidagi izoh.
 */
const course = useStudentCourse()
const router = useRouter()

function openLesson(lesson: CourseLessonDto): void {
  void router.push({ name: 'student-lesson', params: { lessonId: String(lesson.id) } })
}

/*
  ══════════════════════════════════════════════════════════════════════
   NURI YO'LAKDA (loyiha egasi, 2026-10-29)
  ══════════════════════════════════════════════════════════════════════
  Nuri o'quvchi bilan birga yuradi: FAQAT hozirgi dars yonida turadi va
  dars tugagach keyingisiga o'tadi. Modul to'liq tugasa — yo'lak oxirida
  bayram qiladi.

  🔴 HAR IKKI DARS ORASIGA QO'YILMADI (ataylab): o'nta bir xil maskot
     bezakka aylanadi, ko'z unga o'rganib qoladi va "hozirgi holat"
     ma'nosi yo'qoladi; telefonda yo'lak ham keraksiz uzayadi.
  ★ Qulflangan darslar yonida Nuri yo'q — u o'quvchidan oldinga
    yugurmaydi.
  ★ Kayfiyat Bosh sahifadagi bilan BIR XIL (`useStudentMood`) — ikki
    sahifada ikki xil Nuri bo'lmasin. So'rovlar keshdan keladi.
*/
const now = useNow()
const { isSelfStudy } = useMySubscription()
const mood = useStudentMood(now, useStudentSchedule(now))

/** Dars tugab, hozirgi dars almashganda — bir martalik bayram. */
const cheering = ref(false)
let cheerTimer: ReturnType<typeof setTimeout> | undefined
watch(
  () => course.nextLessonId.value,
  (next, previous) => {
    if (previous === undefined || previous === null || next === previous) return
    cheering.value = true
    clearTimeout(cheerTimer)
    cheerTimer = setTimeout(() => {
      cheering.value = false
    }, 2600)
  },
)
onBeforeUnmount(() => clearTimeout(cheerTimer))

const pathMood = computed<MascotMood>(() =>
  cheering.value ? 'celebrate' : (mood.result.value?.mood ?? 'encouraging'),
)

/** Modul yakunlandi — rejadagi barcha darslar tugatilgan. */
function moduleDone(lessons: CourseLessonDto[]): boolean {
  const planned = plannedCount(lessons)
  return planned > 0 && doneCount(lessons) === planned
}

/**
 * Ochiq modul id'si. Boshida — oxirgi marta ochilgan modul, u bo'lmasa
 * hozirgi dars turgan modul.
 *
 * ★ 2026-10-29: dars endi alohida sahifa, ya'ni "orqaga" bosilganda bu
 * sahifa QAYTA yaratiladi. O'quvchi 2-modulni ochib darsga kirgan bo'lsa,
 * qaytganda yana hozirgi dars moduli ochilib, u turgan joy yopilib qolardi
 * (router esa aylantirish o'rnini tiklaydi — tiklangan o'rin boshqa
 * akkordeon ostiga tushardi). Tanlov modul darajasidagi o'zgaruvchida
 * eslab qolinadi: sahifalar orasida yashaydi, sahifa yangilansa unutiladi.
 */
const openModuleId = ref<number | null>(rememberedModuleId)

watch(openModuleId, (id) => {
  rememberedModuleId = id
})

/** Doira uzunligi: 2 × π × 26 (eski `c-ring` radiusi). */
const RING_CIRCUMFERENCE = 163.4

const ringOffset = computed(
  () => RING_CIRCUMFERENCE * (1 - course.progressPercent.value / 100),
)

// Daraxt kelgach hozirgi dars turgan modulni ochamiz (eski `openMod` mantiqi).
watch(
  () => [course.modules.value, course.nextLessonId.value] as const,
  ([modules, currentId]) => {
    if (modules.length === 0) return
    // Eslab qolingan modul hali ham shu kursda bo'lsa — tegilmaydi. Yo'q
    // bo'lsa (boshqa akkaunt shu tabda kirgan, modul o'chirilgan) sukutga
    // tushamiz, aks holda hech bir modul ochilmay qolardi.
    const kept = openModuleId.value
    if (kept !== null && modules.some((module) => module.id === kept)) return
    const owner = modules.find((module) =>
      (module.lessons ?? []).some((lesson) => lesson.id === currentId),
    )
    openModuleId.value = owner?.id ?? modules[0]?.id ?? null
  },
  { immediate: true },
)

function toggleModule(moduleId: number): void {
  openModuleId.value = openModuleId.value === moduleId ? null : moduleId
}

/*
  MODUL HISOBLAGICHI ham kurs doirasi bilan AYNI qoidaga bo'ysunadi
  (`countsTowardProgress`): surat — tugatilgan darslar, maxraj — o'quv
  rejasidagi darslar. Aks holda bitta ekranda ikki xil arifmetika bo'lardi:
  doira 12/20, modullar esa jami 12/28 ko'rsatardi.

  ★ To'liq `BeforeGroupStart` moduldan "0/0" chiqadi — bu HALOL: guruh bu
    modulni umuman o'tmaydi.
*/
function doneCount(lessons: CourseLessonDto[]): number {
  return lessons.filter((lesson) => countsTowardProgress(lesson) && lesson.completed).length
}

function plannedCount(lessons: CourseLessonDto[]): number {
  return lessons.filter(countsTowardProgress).length
}
</script>

<template>
  <!--
    ================= DESKTOP SETKASI (≥1024px) =================
    `docs/MOSLASHUVCHANLIK.md` 6.3-jadval: `lg:grid-cols-[minmax(0,1fr)_320px]`.
    Chapda modullar akkordeoni va "ilon izi" dars yo'lakchasi, o'ngda 320px
    lik yon reyka — kurs jarayoni doirasi va vazifa/test/yozuv havolalari.

    NEGA: ilgari doira sahifaning ENG TEPASIDA, havolalar esa ENG PASTIDA
    turardi. 1600px lik ustunda ular orasida modullar ro'yxati cho'zilib,
    ikkalasi bir-biriga aloqasiz "yetim" blok bo'lib ko'rinardi.

    ★ NEGA HAR BIR BLOK ALOHIDA SETKA KATAGI, bitta `<aside>` ichida EMAS:
    telefondagi tartib AYNAN shu qolishi shart (doira -> modullar ->
    havolalar), ya'ni DOM'da modullar doira bilan havolalar ORASIDA turadi.
    Ularni bitta o'ramga yig'sak telefon tartibi buzilardi. Shuning uchun
    katak ANIQ ko'rsatiladi (`lg:col-start-*` / `lg:row-start-*`), DOM
    tartibi esa tegilmaydi — telefonda bu klasslarning hech biri
    qo'llanmaydi va sahifa oddiy blok oqimi bo'lib qolaveradi.

    ★ `lg:items-start` SHART: sukut bo'yicha setka bandi satr balandligiga
    cho'ziladi, cho'zilgan bandda esa `sticky` ga siljish joyi qolmaydi.
  -->
  <div class="lg:grid lg:grid-cols-[minmax(0,1fr)_320px] lg:items-start lg:gap-x-8">
    <!--
      ★ `lg:self-center`: o'ng katakda 62px lik doira kartochkasi turadi,
      chapda esa bitta kichkina yorliq — tepaga yopishtirilsa u ~70px bo'sh
      joy ustida osilib qolardi. Markazga tenglashtirilsa yorliq shu satrning
      sarlavhasi bo'lib o'qiladi.
    -->
    <h2
      class="mb-3 ml-1 mt-2 flex items-center gap-[7px] text-xs font-bold uppercase tracking-[1.4px] text-slate-400 lg:col-start-1 lg:row-start-1 lg:self-center"
    >
      <AppIcon
        name="book"
        :size="15"
      />
      O‘quv
    </h2>

    <!--
      Holat bloklari (yuklanish / xato / kurs yo'q) CHAP ustunga tushadi:
      o'ng reykadagi havolalar ular bilan birga YO'QOLMAYDI — vazifa va
      testlar kurs daraxtidan mustaqil ro'yxatlar, kurs kelmasa ham ochiladi.
    -->
    <div
      v-if="course.isPending.value"
      class="space-y-3 lg:col-start-1 lg:row-start-2"
    >
      <div
        v-for="index in 3"
        :key="index"
        class="h-24 animate-pulse rounded-xl border border-line bg-ink-900"
      />
    </div>

    <div
      v-else-if="course.error.value !== null"
      class="rounded-xl border border-rose-500/25 bg-rose-500/10 px-5 py-6 text-center lg:col-start-1 lg:row-start-2"
      role="alert"
    >
      <p
        class="text-sm text-rose-200"
        v-text="course.error.value"
      />
      <BaseButton
        class="mt-4"
        size="sm"
        variant="secondary"
        :loading="course.isFetching.value"
        @click="course.refetch()"
      >
        Qayta urinish
      </BaseButton>
    </div>

    <!--
      Kurs biriktirilmagan — matn eski ilovadan AYNAN
      (`renderCourseUI()` dagi `COURSE.no_course` shoxi).
    -->
    <div
      v-else-if="course.hasNoCourse.value || course.lessonCount.value === 0"
      class="rounded-xl border border-line bg-ink-900 px-[18px] py-[26px] text-center lg:col-start-1 lg:row-start-2"
    >
      <p class="text-[15px] font-bold">
        Kurs hali biriktirilmagan
      </p>
      <p class="mt-[7px] text-[13px] leading-relaxed text-slate-400">
        {{
          isSelfStudy
            ? 'Kurs hali ochilmagan. To‘lov tasdiqlangach darslar shu yerda paydo bo‘ladi.'
            : 'Guruhingizga video kurs ulanmagan. O‘quv bo‘limi ulagach shu yerda paydo bo‘ladi.'
        }}
      </p>
    </div>

    <template v-else>
      <!--
        Kurs jarayoni (eski `.c-hero`) — desktopda o'ng reykaning boshi
        (`lg:col-start-2 lg:row-start-1`).
      -->
      <section
        class="mb-3.5 mt-3 flex items-center gap-4 rounded-[18px] border border-line bg-ink-900 p-4 lg:col-start-2 lg:row-start-1 lg:mt-0"
      >
        <div class="relative size-[62px] shrink-0">
          <svg
            width="62"
            height="62"
            viewBox="0 0 62 62"
            class="-rotate-90"
            aria-hidden="true"
          >
            <!--
              Halqa YO'LI (to'lmagan qismi). Ilgari `rgb(255 255 255 / .1)`
              QOTIB QOLGAN edi — oq kartochkada u UMUMAN ko'rinmasdi
              (oq ustiga 10% oq), ya'ni foiz halqasining "qolgan qismi"
              yo'qolib, jarayon 100% dek tuyulardi.
            -->
            <circle
              cx="31"
              cy="31"
              r="26"
              fill="none"
              class="stroke-ink-750"
              stroke-width="5"
            />
            <circle
              cx="31"
              cy="31"
              r="26"
              fill="none"
              stroke="var(--color-brand-500)"
              stroke-width="5"
              stroke-linecap="round"
              :stroke-dasharray="RING_CIRCUMFERENCE"
              :stroke-dashoffset="ringOffset"
            />
          </svg>
          <i class="absolute inset-0 flex items-center justify-center text-sm font-extrabold not-italic">
            {{ course.progressPercent.value }}%
          </i>
        </div>

        <div class="min-w-0 flex-1">
          <p class="text-[17px] font-extrabold leading-tight">
            Kurs davomi
          </p>
          <!--
            ★ ESKI ILOVA MATNI QAYTARILDI (2026-08-13, R9).

            Bu yerda ilgari "N / M dars ochilgan" turardi va izohda "server
            darsning TUGATILGANINI bermaydi" deb yozilgan edi. IZOH NOTO'G'RI
            EDI: `CourseLessonDto.completed` WAVE 2 dan beri keladi, faqat
            frontend tipida maydon yo'q edi. Endi hisob AYNAN eski
            ilovadagidek — "N / M dars tugatilgan"
            (dizayn pariteti qoidasi: matn eski ilova bilan bir xil bo'lishi
            shart, "ochilgan" esa CHEKINISH edi).

            ★ MAXRAJ `lessonCount` EMAS, `plannedCount`: guruh boshlamagan
              qismdagi darslar (`BeforeGroupStart`) hech qachon o'tilmaydi va
              maxrajda qolsa progress abadiy qotib qolardi.
          -->
          <p class="mt-1 text-[12.5px] text-slate-400">
            {{ course.completedCount.value }} / {{ course.plannedCount.value }} dars tugatilgan
          </p>
          <!--
            Jarayon chizig'i yo'li: `bg-white/10` oq sirtda ko'rinmaydi.

            2026-08-29: to'ldirish `bg-brand-500` DAN `bg-brand-vivid` GA.
            Yorqin yashil (#00a36c) — sahifadagi yagona "nur" nuqtasi.
            U KATTA YUZA rangi; mayda matnda ishlatilmaydi (oq ustida
            atigi 3.25:1), lekin chiziq va diagrammada aynan shu kerak.
          -->
          <div class="mt-2 h-[5px] overflow-hidden rounded-sm bg-ink-750">
            <span
              class="block h-full rounded-sm bg-brand-vivid transition-[width] duration-500"
              :style="{ width: `${course.progressPercent.value}%` }"
            />
          </div>
        </div>
      </section>

      <!--
        Modullar (eski `.c-mod`) — desktopda CHAP ustun.

        ★ O'RAM `<div>` QO'SHILDI (telefonga ta'sirsiz): setkada modullar
        ro'yxati BITTA band bo'lishi kerak, aks holda har bir modul o'z
        satrini olib, o'ng reyka ular orasiga tarqab ketardi. Telefonda bu
        o'ram chegarasiz/to'ldirishsiz oddiy blok — oxirgi modulning
        `mb-2.5` si avvalgidek quyidagi sarlavhaning `mt-6` si bilan
        yig'iladi (24px), ya'ni bo'shliqlar bir piksel ham o'zgarmaydi.
      -->
      <div class="lg:col-start-1 lg:row-start-2">
        <section
          v-for="(module, moduleIndex) in course.modules.value"
          :key="module.id"
          class="mb-2.5 overflow-hidden rounded-xl border border-line bg-ink-900"
        >
          <!--
            `hover:bg-ink-800` — akkordeon sarlavhasi bosiladigan element,
            desktopda sichqoncha ostida buni bildirishi kerak. Tailwind v4
            `hover:` ni `@media (hover: hover)` ga o'raydi, shuning uchun
            teginishli ekranda holat "yopishib" qolmaydi.
          -->
          <button
            type="button"
            class="flex min-h-11 w-full select-none items-center gap-3 px-[15px] py-3.5 text-left transition-colors hover:bg-ink-800"
            :aria-expanded="openModuleId === module.id"
            @click="toggleModule(module.id)"
          >
            <span
              class="flex size-[30px] shrink-0 items-center justify-center rounded-[9px] bg-brand-500/15 text-[12.5px] font-extrabold text-brand-500"
              aria-hidden="true"
            >
              {{ moduleIndex + 1 }}
            </span>
            <span class="min-w-0 flex-1">
              <span
                class="block text-[14.5px] font-bold leading-snug"
                v-text="module.name"
              />
              <!-- Matn kurs doirasi bilan bir xil o'lchovda: "tugatilgan". -->
              <span class="mt-0.5 block text-[11.5px] font-medium text-slate-400">
                {{ doneCount(module.lessons ?? []) }}/{{ plannedCount(module.lessons ?? []) }} dars tugatilgan
              </span>
            </span>
            <AppIcon
              name="chevron-right"
              :size="18"
              class="shrink-0 text-slate-400 transition-transform duration-200"
              :class="openModuleId === module.id ? 'rotate-90' : ''"
            />
          </button>

          <div
            v-if="openModuleId === module.id"
            class="border-t border-line"
          >
            <CourseLessonPath
              :lessons="module.lessons ?? []"
              :current-lesson-id="course.nextLessonId.value"
              @open="openLesson"
            >
              <template #current>
                <MascotAvatar
                  :mood="pathMood"
                  :size="56"
                />
              </template>
              <template #end>
                <div
                  v-if="moduleDone(module.lessons ?? [])"
                  class="mx-auto mt-3 flex w-fit items-center gap-3 rounded-2xl bg-brand-500/10 px-4 py-2.5"
                >
                  <MascotAvatar
                    mood="celebrate"
                    :size="52"
                  />
                  <span class="text-[13px] font-bold text-brand-500">
                    Modul tugadi! Qoyil, opa.
                  </span>
                </div>
              </template>
            </CourseLessonPath>
          </div>
        </section>
      </div>
    </template>
  </div>
</template>
