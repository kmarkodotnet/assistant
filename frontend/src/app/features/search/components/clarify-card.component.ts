import { Component, ChangeDetectionStrategy, input, output } from '@angular/core';
import type { ClarifyOption } from '../models/search.dto';

/**
 * Tisztázó visszakérdezés kártya (07-llm-melyebb-integracio B3) — akkor jelenik meg, ha egy
 * RefMatcher-feloldás több találatot adott. NEM műveletvégzés: nincs proposalToken, nincs
 * confirm-kapu. A gombok a választás után elrejtve (answered input), kétszeri válasz ellen.
 */
@Component({
  selector: 'app-clarify-card',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex justify-start mb-3">
      <div class="max-w-[90%] w-full">
        <div class="border border-primary-300 bg-primary-50 rounded-2xl rounded-tl-sm px-4 py-3 shadow-sm">
          <p class="text-sm leading-relaxed mb-3">{{ question() }}</p>

          @if (!answered()) {
            <div class="flex flex-wrap items-center gap-2">
              @for (option of options(); track option.label) {
                <button
                  data-testid="clarify-option"
                  (click)="optionChosen.emit(option)"
                  class="px-3 py-1.5 text-xs font-medium rounded-lg border border-primary-300 bg-[var(--color-bg)] hover:bg-primary-100 transition-colors"
                >{{ option.label }}) {{ option.ref }}</button>
              }
            </div>
          } @else {
            <p data-testid="clarify-answered" class="text-xs font-medium text-[var(--color-text-muted)]">
              Válasz elküldve.
            </p>
          }
        </div>
      </div>
    </div>
  `,
})
export class ClarifyCardComponent {
  question = input.required<string>();
  options = input.required<ClarifyOption[]>();
  answered = input(false);

  optionChosen = output<ClarifyOption>();
}
