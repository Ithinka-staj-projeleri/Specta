import { Component, input } from '@angular/core';
import { DateOnlyPipe } from '../../../../shared/pipes/date-only.pipe';
import { LocalDatePipe } from '../../../../shared/pipes/local-date-pipe';
import { REQUEST_DECISION_LABELS, RequestDecision } from '../request-decision';

/** A project's filled-in rejection / postponement decisions, newest first, with the form's field names. */
@Component({
    selector: 'app-request-decision-list',
    imports: [DateOnlyPipe, LocalDatePipe],
    templateUrl: './request-decision-list.component.html',
    styleUrl: './request-decision-list.component.scss',
})
export class RequestDecisionListComponent {
    readonly decisions = input.required<RequestDecision[]>();

    protected readonly decisionLabels = REQUEST_DECISION_LABELS;
}
