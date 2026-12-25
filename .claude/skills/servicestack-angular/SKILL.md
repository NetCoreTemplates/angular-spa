---
name: servicestack-angular
description: Build Angular UI that calls ServiceStack APIs with JsonServiceClient and the App's Tailwind components. Use when a page or component needs to load or save data, show API errors, render forms, inputs or data grids, upload files, or require users to be signed in.
---

# ServiceStack Angular UI

`AGENTS.md` has the rules for this project. Follow it where it differs from this skill.

All APIs are called with the generated Request DTOs in `src/dtos`. If one is missing or out of date, restart the .NET App instead of editing the file.

Components are standalone, use signals for state and `inject()` for dependencies. The examples use the Bookings APIs, which not every project has.

## Call APIs

Inject `JsonServiceClient`. Its `api`, `apiVoid` and `apiForm` methods **never throw**, so don't use `try/catch`. They return either a `response` or an `error`.

`ApiState` shares the API's loading and error state with the components in `src/components`. Call `begin()` before the API and `complete(api.error)` after it:

```ts
import { Component, OnInit, inject, signal } from '@angular/core';
import { JsonServiceClient } from '@servicestack/client';
import { Booking, QueryBookings } from 'src/dtos';
import { ApiState, provideApiState, tailwindComponents } from 'src/components';

@Component({
    selector: 'app-latest-bookings',
    providers: [...provideApiState()],
    imports: [...tailwindComponents()],
    template: `
        <form-loading text="Loading..."></form-loading>
        <error-summary></error-summary>
        @if (bookings().length > 0) {
            <data-grid [items]="bookings()" [selectedColumns]="['id', 'name', 'roomType', 'cost']"></data-grid>
        }
    `,
})
export class LatestBookingsComponent implements OnInit {
    private client = inject(JsonServiceClient);
    private api = inject(ApiState);

    bookings = signal<Booking[]>([]);

    async ngOnInit() {
        this.api.begin();
        const api = await this.client.api(new QueryBookings({ orderByDesc: 'Id', take: 10 }));
        if (api.succeeded) this.bookings.set(api.response!.results);
        this.api.complete(api.error);
    }
}
```

- Add `...provideApiState()` to the `providers` of each component that calls APIs, otherwise they all share the same loading and error state
- Use `apiVoid` for APIs that return nothing (`IReturnVoid`), like most Delete APIs
- Use `apiForm(new CreateContact(), new FormData(form))` with an empty Request DTO for file uploads
- Query APIs return `response.results`. `response.total` is 0 unless you send `include: 'total'`

## Forms

Errors for a field are shown next to the input with the same `id`, and `error-summary` shows the rest. `except` lists the fields that show their own errors:

```ts
import { Component, inject, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { JsonServiceClient } from '@servicestack/client';
import { CreateBooking, RoomType } from 'src/dtos';
import { ApiState, provideApiState, tailwindComponents } from 'src/components';
import { MetadataService } from 'src/components/services/metadata.service';

@Component({
    selector: 'app-new-booking',
    providers: [...provideApiState()],
    imports: [FormsModule, ...tailwindComponents()],
    template: `
        <form (ngSubmit)="save()">
            <error-summary except="name,roomType"></error-summary>
            <text-input id="name" name="name" [(ngModel)]="request.name"></text-input>
            <select-input id="roomType" name="roomType" [options]="meta.enumOptions('RoomType')" [(ngModel)]="request.roomType"></select-input>
            <primary-button type="submit" [disabled]="api.loading()">Save</primary-button>
        </form>
    `,
})
export class NewBookingComponent {
    private client = inject(JsonServiceClient);
    meta = inject(MetadataService);
    api = inject(ApiState);

    done = output<string>();
    request = new CreateBooking({ name: '', roomType: RoomType.Single, roomNumber: 1, cost: 100, bookingStartDate: new Date().toISOString() });

    async save() {
        this.api.begin();
        const api = await this.client.api(this.request);
        this.api.complete(api.error);
        if (api.succeeded) this.done.emit(api.response!.id);
    }
}
```

- Every input needs an `id`, and a `name` inside a form
- Validation is on the C# Request DTO. Don't repeat it in TypeScript
- `src/components/index.ts` lists the other components, like `textarea-input`, `checkbox-input` and `confirm-delete`

If it exists, `src/app/bookings` is a complete example with list, create and edit pages.

## Authentication

- Add `canActivate: [authGuard]` from `src/guards` to a route that needs the user to be signed in. It doesn't check roles
- Inject `AuthService` from `src/services/auth.service` for `user()`, `signedIn()` and `hasRole('Employee')`
- This only controls what's displayed. The API also needs its own auth attribute

## Verify

Run `npm run build` in `MyApp.Client`, which also type checks templates, then view the page in the running App.
