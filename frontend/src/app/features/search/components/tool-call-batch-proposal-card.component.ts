import {
  Component,
  ChangeDetectionStrategy,
  input,
  output,
  computed,
} from '@angular/core';
import type {
  ToolCallBatchProposal,
  ToolCallBatchItemResult,
  ToolCallStatus,
} from '../models/search.dto';

/**
 * Megerősítő kártya 2-3 összefüggő tool-hívási javaslathoz, EGY jóváhagyással
 * (api-design.md §16.3.3, 07-llm-melyebb-integracio C2). Minden tétel a saját
 * proposalToken-jén keresztül fut, a végrehajtás eredménye TÉTELENKÉNTI — egy
 * tétel sikertelensége nem törli a másik tétel már megtörtént végrehajtását,
 * és a kártya ezt tétel-szinten, nem összevontan jelzi.
 */
@Component({
  selector: 'app-tool-call-batch-proposal-card',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex justify-start mb-3">
      <div class="max-w-[90%] w-full">
        <div class="border border-warn-300 bg-warn-50 rounded-2xl rounded-tl-sm px-4 py-3 shadow-sm">
          <div class="flex items-center justify-between mb-2">
            <span class="text-xs font-semibold text-warn-800 uppercase tracking-wide">
              AI parancs-javaslat ({{ proposal().items.length }} tétel)
            </span>
          </div>

          <div class="space-y-2 mb-3">
            @for (item of proposal().items; track item.proposalToken; let i = $index) {
              <div class="rounded-xl border border-warn-200 bg-[var(--color-bg)] px-3 py-2">
                <p class="text-sm leading-relaxed">{{ i + 1 }}. {{ item.summary }}</p>

                @if (item.parameters.length > 0) {
                  <div class="mt-1.5 divide-y divide-warn-100">
                    @for (param of item.parameters; track param.label) {
                      <div class="flex items-center justify-between py-1 text-xs">
                        <span class="text-[var(--color-text-muted)]">{{ param.label }}</span>
                        <span class="font-medium text-right">{{ param.value }}</span>
                      </div>
                    }
                  </div>
                }

                @if (item.warnings.length > 0) {
                  <ul class="mt-1 space-y-0.5">
                    @for (warning of item.warnings; track warning) {
                      <li class="text-xs text-warn-800">⚠ {{ warning }}</li>
                    }
                  </ul>
                }

                @if (resultFor(item.proposalToken); as result) {
                  <p
                    [attr.data-testid]="'toolcall-batch-item-result-' + i"
                    class="mt-1.5 text-xs font-medium"
                    [class.text-success-700]="result.executed"
                    [class.text-danger-700]="!result.executed"
                  >
                    {{ result.executed ? '✓ ' + (result.summary ?? 'Végrehajtva.') : '✗ ' + (result.error ?? 'Nem sikerült.') }}
                  </p>
                }
              </div>
            }
          </div>

          @if (isPending()) {
            <div class="flex items-center gap-2">
              <button
                data-testid="toolcall-batch-confirm"
                [disabled]="isExecuting()"
                (click)="confirm.emit()"
                class="px-3 py-1.5 text-xs font-medium rounded-lg bg-success-600 text-white hover:bg-success-700 transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              >Összes jóváhagyása</button>
              <button
                data-testid="toolcall-batch-reject"
                [disabled]="isExecuting()"
                (click)="reject.emit()"
                class="px-3 py-1.5 text-xs font-medium rounded-lg border border-danger-300 text-danger-700 hover:bg-danger-50 transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              >Összes elutasítása</button>
            </div>
          } @else if (status() === 'rejected') {
            <p data-testid="toolcall-batch-result" class="text-xs font-medium text-[var(--color-text-muted)]">
              Elutasítva — nem történt módosítás.
            </p>
          }
        </div>
      </div>
    </div>
  `,
})
export class ToolCallBatchProposalCardComponent {
  proposal = input.required<ToolCallBatchProposal>();
  status = input<ToolCallStatus>('pending');
  results = input<ToolCallBatchItemResult[] | null>(null);

  confirm = output<void>();
  reject = output<void>();

  isPending = computed(() => this.status() === 'pending' || this.status() === 'executing');
  isExecuting = computed(() => this.status() === 'executing');

  resultFor(proposalToken: string): ToolCallBatchItemResult | undefined {
    return this.results()?.find(r => r.proposalToken === proposalToken);
  }
}
