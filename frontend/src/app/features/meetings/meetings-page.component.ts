import { Component } from '@angular/core';
import { takesRecords } from '../../shared/models/project-status';
import { ProjectPickerComponent } from '../../shared/components/project-picker/project-picker.component';
import { MeetingListComponent } from './meeting-list/meeting-list.component';

/** Menu page: the meeting minutes of the project chosen at the top. The project detail page shows the same list. */
@Component({
  imports: [ProjectPickerComponent, MeetingListComponent],
  selector: 'app-meetings-page',
  styleUrl: './meetings-page.component.scss',
  templateUrl: './meetings-page.component.html',
})
export class MeetingsPageComponent {
  /** Değerlendirmede, Planlandı and Devam Ediyor take records; the project detail tabs use the same rule. */
  readonly takesRecords = takesRecords;
}
